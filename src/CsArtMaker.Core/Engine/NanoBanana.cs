// Copyright (c) 2026 Niduus. All rights reserved.
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SkiaSharp;

namespace CsArtMaker.Engine;

/// <summary>One picture sent to Google as a reference, with what it shows (said in the prompt).</summary>
public sealed record NanoReference( string Path, string Label );

/// <summary>
/// Nano Banana (3 by default, or Pro): Google's online image model (Gemini image API), used with the person's own API key when
/// Settings > Art model says so. It takes the description plus up to 14 reference pictures (card art, design
/// sheet crops, the canonical face) and paints at 1K/2K/4K in one call, so no local engine, LoRA or finish pass.
/// The key is kept in the Art Maker folder, encrypted to this Windows user. Nothing is sent unless it is chosen.
/// </summary>
public static class NanoBanana
{
	public const string Endpoint = "https://generativelanguage.googleapis.com/v1beta";
	public const int MaxReferences = 14;
	public static readonly string[] Models = { "gemini-nano-banana-3", "gemini-3-pro-image", "nano-banana-pro-preview", "gemini-3.1-flash-image" };
	public static readonly string[] Sizes = { "1K", "2K", "4K" };
	static readonly (string Name, double Ratio)[] Ratios =
	{
		("1:1", 1.0), ("2:3", 2 / 3.0), ("3:2", 1.5), ("3:4", 0.75), ("4:3", 4 / 3.0), ("4:5", 0.8), ("5:4", 1.25),
		("9:16", 9 / 16.0), ("16:9", 16 / 9.0), ("21:9", 21 / 9.0),
	};

	/// <summary>Swapped out by tests.</summary>
	public static HttpMessageHandler Handler { get; set; }

	// ------------------------------------------------------------------ key

	static string KeyFile( ArtHome home ) => System.IO.Path.Combine( home.Root, "google-key.dat" );

	public static bool HasKey( ArtHome home ) => !string.IsNullOrWhiteSpace( Key( home ) );

	/// <summary>The saved key, or GEMINI_API_KEY / GOOGLE_API_KEY from the environment.</summary>
	public static string Key( ArtHome home )
	{
		try
		{
			var file = KeyFile( home );
			if ( File.Exists( file ) )
			{
				var bytes = File.ReadAllBytes( file );
				if ( OperatingSystem.IsWindows() )
					bytes = ProtectedData.Unprotect( bytes, null, DataProtectionScope.CurrentUser );
				var key = Encoding.UTF8.GetString( bytes ).Trim();
				if ( key.Length > 0 )
					return key;
			}
		}
		catch ( Exception e )
		{
			home.Log( "google key: " + e.Message );
		}
		return Environment.GetEnvironmentVariable( "GEMINI_API_KEY" ) ?? Environment.GetEnvironmentVariable( "GOOGLE_API_KEY" ) ?? "";
	}

	/// <summary>Saves (or with an empty key, forgets) the key. Encrypted to this Windows user.</summary>
	public static void SaveKey( ArtHome home, string key )
	{
		var file = KeyFile( home );
		key = (key ?? "").Trim();
		if ( key.Length == 0 )
		{
			if ( File.Exists( file ) )
				File.Delete( file );
			return;
		}
		var bytes = Encoding.UTF8.GetBytes( key );
		if ( OperatingSystem.IsWindows() )
			bytes = ProtectedData.Protect( bytes, null, DataProtectionScope.CurrentUser );
		Directory.CreateDirectory( home.Root );
		File.WriteAllBytes( file, bytes );
	}

	/// <summary>True when Settings choose Nano Banana Pro and a key is there.</summary>
	public static bool Active( ArtHome home ) =>
		(ArtSettings.Load( home ).Quality?.ArtModel ?? "sd15") == "nano" && HasKey( home );

	/// <summary>True when Settings choose it but no key is saved (the app says so instead of painting locally).</summary>
	public static bool ChosenWithoutKey( ArtHome home ) =>
		(ArtSettings.Load( home ).Quality?.ArtModel ?? "sd15") == "nano" && !HasKey( home );

	// ------------------------------------------------------------------ requests

	/// <summary>The supported aspect ratio closest to width:height.</summary>
	public static string AspectFor( int width, int height )
	{
		var r = width / (double)Math.Max( 1, height );
		return Ratios.OrderBy( x => Math.Abs( Math.Log( x.Ratio / r ) ) ).First().Name;
	}

	/// <summary>The request body: the text first, then each picture (references, and the picture being edited).</summary>
	/// <summary>
	/// The request body: the text first, then each picture (references, and the picture being edited). system is
	/// the house rules block (NanoRules), sent as the system instruction so it ranks above the request itself.
	/// </summary>
	public static string Body( string prompt, IEnumerable<string> pictures, string aspect, string size, bool transparent = false, string system = null )
	{
		var parts = new List<object> { new { text = prompt } };
		foreach ( var p in pictures )
			parts.Add( new { inlineData = new { mimeType = "image/jpeg", data = Convert.ToBase64String( Jpeg( p, 1536 ) ) } } );
		var config = new
		{
			responseModalities = new[] { "IMAGE" },
			imageConfig = transparent
				? (object)new { aspectRatio = aspect, imageSize = size, background = "TRANSPARENT" }
				: new { aspectRatio = aspect, imageSize = size },
		};
		object body = string.IsNullOrWhiteSpace( system )
			? new { contents = new[] { new { role = "user", parts } }, generationConfig = config }
			: new { systemInstruction = new { parts = new[] { new { text = system } } }, contents = new[] { new { role = "user", parts } }, generationConfig = config };
		return JsonSerializer.Serialize( body );
	}

	/// <summary>Token counts Google reports for one call (0 when it reports none).</summary>
	public static (int Input, int Output) Usage( string json )
	{
		try
		{
			using var doc = JsonDocument.Parse( json );
			if ( !doc.RootElement.TryGetProperty( "usageMetadata", out var u ) )
				return (0, 0);
			var input = u.TryGetProperty( "promptTokenCount", out var a ) && a.TryGetInt32( out var ai ) ? ai : 0;
			var output = u.TryGetProperty( "candidatesTokenCount", out var b ) && b.TryGetInt32( out var bi ) ? bi : 0;
			if ( u.TryGetProperty( "thoughtsTokenCount", out var t ) && t.TryGetInt32( out var ti ) )
				output += ti;
			return (input, output);
		}
		catch ( JsonException )
		{
			return (0, 0);
		}
	}

	/// <summary>A picture as JPEG, long side at most maxSide (keeps the request small; transparent areas go grey).</summary>
	public static byte[] Jpeg( string path, int maxSide )
	{
		using var source = SKBitmap.Decode( path ) ?? throw new InvalidOperationException( $"Can't read the picture {path}" );
		var scale = Math.Min( 1.0, maxSide / (double)Math.Max( source.Width, source.Height ) );
		var w = Math.Max( 1, (int)Math.Round( source.Width * scale ) );
		var h = Math.Max( 1, (int)Math.Round( source.Height * scale ) );
		using var flat = new SKBitmap( w, h );
		using ( var canvas = new SKCanvas( flat ) )
		{
			canvas.Clear( new SKColor( 200, 200, 204 ) );
			using var paint = new SKPaint { FilterQuality = SKFilterQuality.High };
			canvas.DrawBitmap( source, new SKRect( 0, 0, w, h ), paint );
		}
		using var image = SKImage.FromBitmap( flat );
		using var data = image.Encode( SKEncodedImageFormat.Jpeg, 92 );
		return data.ToArray();
	}

	/// <summary>Reads the pictures out of an answer; explains a refusal or an error.</summary>
	public static List<byte[]> Images( string json )
	{
		using var doc = JsonDocument.Parse( json );
		var root = doc.RootElement;
		if ( root.TryGetProperty( "error", out var error ) )
			throw new InvalidOperationException( "Google: " + (error.TryGetProperty( "message", out var m ) ? m.GetString() : error.ToString()) );
		var images = new List<byte[]>();
		var reasons = new List<string>();
		var words = new List<string>();
		if ( root.TryGetProperty( "promptFeedback", out var feedback ) && feedback.TryGetProperty( "blockReason", out var block ) )
			reasons.Add( "blocked: " + block.GetString() );
		if ( root.TryGetProperty( "candidates", out var candidates ) )
		{
			foreach ( var c in candidates.EnumerateArray() )
			{
				if ( c.TryGetProperty( "finishReason", out var fr ) && fr.GetString() is { } reason && reason != "STOP" )
					reasons.Add( reason );
				if ( !c.TryGetProperty( "content", out var content ) || !content.TryGetProperty( "parts", out var parts ) )
					continue;
				foreach ( var part in parts.EnumerateArray() )
				{
					// Pro "thinks" in draft pictures first; only the final ones count.
					if ( part.TryGetProperty( "thought", out var thought ) && thought.ValueKind == JsonValueKind.True )
						continue;
					var inline = part.TryGetProperty( "inlineData", out var a ) ? a : part.TryGetProperty( "inline_data", out var b ) ? b : default;
					if ( inline.ValueKind == JsonValueKind.Object && inline.TryGetProperty( "data", out var data ) )
						images.Add( Convert.FromBase64String( data.GetString() ?? "" ) );
					else if ( part.TryGetProperty( "text", out var text ) )
						words.Add( text.GetString() ?? "" );
				}
			}
		}
		if ( images.Count == 0 )
		{
			var why = string.Join( "; ", reasons.Concat( words.Where( w => !string.IsNullOrWhiteSpace( w ) ).Take( 1 ) ) );
			throw new InvalidOperationException( "Google sent no picture" + (why.Length > 0 ? $" ({why})." : ".") );
		}
		return images;
	}

	static HttpClient Client( string key )
	{
		var client = Handler is null ? new HttpClient() : new HttpClient( Handler, false );
		client.Timeout = TimeSpan.FromMinutes( 5 );
		client.DefaultRequestHeaders.Add( "x-goog-api-key", key );
		return client;
	}

	/// <summary>
	/// Paints one picture. Returns the PNG/JPEG bytes Google sent. transparent asks for a real transparent PNG
	/// (a model that can't is asked again without it; the caller cuts the figure out on this PC then). system is
	/// the house rules block. Each picture is checked against the monthly cap first and logged in spend.json.
	/// </summary>
	public static async Task<byte[]> Paint( ArtHome home, string model, string prompt, IEnumerable<string> pictures, string aspect, string size, CancellationToken cancel,
		bool transparent = false, string system = null, string spendFor = "" )
	{
		var q = ArtSettings.Load( home ).Quality ?? new QualitySettings();
		var price = NanoSpend.PicturePrice( model, size, q.NanoPicturePrice );
		NanoSpend.EnsureRoom( home, q, price, "painting " + (string.IsNullOrWhiteSpace( spendFor ) ? "a picture" : spendFor) );
		var list = pictures.ToList();
		(byte[] Bytes, string Json) answer;
		if ( transparent )
		{
			try
			{
				answer = await PaintOnce( home, model, prompt, list, aspect, size, true, system, cancel );
				Log( home, "paint", model, size, price, answer.Json, spendFor );
				return answer.Bytes;
			}
			catch ( InvalidOperationException e ) when ( e.Message.Contains( "background", StringComparison.OrdinalIgnoreCase ) || e.Message.Contains( "INVALID_ARGUMENT" ) )
			{
				home.Log( "google: transparent background refused, asking for a plain backdrop: " + e.Message );
			}
		}
		answer = await PaintOnce( home, model, prompt, list, aspect, size, false, system, cancel );
		Log( home, "paint", model, size, price, answer.Json, spendFor );
		return answer.Bytes;
	}

	static void Log( ArtHome home, string kind, string model, string size, double cost, string json, string spendFor )
	{
		var (input, output) = Usage( json );
		NanoSpend.Add( home, new SpendEntry { Kind = kind, Model = model, Size = size, Cost = cost, InputTokens = input, OutputTokens = output, For = spendFor ?? "" } );
	}

	static async Task<(byte[] Bytes, string Json)> PaintOnce( ArtHome home, string model, string prompt, List<string> pictures, string aspect, string size, bool transparent, string system, CancellationToken cancel )
	{
		var json = await Post( home, model, Body( prompt, pictures, aspect, size, transparent, system ), cancel );
		if ( !string.IsNullOrWhiteSpace( system ) && RefusedSystem( json ) )
		{
			// A model that won't take a system instruction gets the rules at the top of the prompt instead.
			home.Log( "google: system instruction refused, sending the rules inside the prompt" );
			json = await Post( home, model, Body( system + "\n\n" + prompt, pictures, aspect, size, transparent ), cancel );
		}
		return (Images( json )[0], json);
	}

	static bool RefusedSystem( string json ) =>
		json.Contains( "\"error\"" ) && json.Contains( "INVALID_ARGUMENT" ) && json.Contains( "system", StringComparison.OrdinalIgnoreCase );

	static async Task<string> Post( ArtHome home, string model, string body, CancellationToken cancel )
	{
		var key = Key( home );
		if ( string.IsNullOrWhiteSpace( key ) )
			throw new InvalidOperationException( "Nano Banana needs your Google API key (Settings > Art model)." );
		using var client = Client( key );
		using var content = new StringContent( body, Encoding.UTF8 );
		content.Headers.ContentType = new MediaTypeHeaderValue( "application/json" );
		using var answer = await client.PostAsync( $"{Endpoint}/models/{Uri.EscapeDataString( model )}:generateContent", content, cancel );
		var json = await answer.Content.ReadAsStringAsync( cancel );
		if ( !answer.IsSuccessStatusCode && !json.TrimStart().StartsWith( '{' ) )
			throw new InvalidOperationException( $"Google answered {(int)answer.StatusCode} {answer.ReasonPhrase}." );
		return json;
	}

	/// <summary>
	/// Asks a text model about some pictures and returns its answer text (asked for as JSON). Used by the likeness
	/// check; logged in spend.json as a "check".
	/// </summary>
	public static async Task<string> Ask( ArtHome home, string model, string prompt, IEnumerable<string> pictures, CancellationToken cancel, string spendFor = "" )
	{
		var q = ArtSettings.Load( home ).Quality ?? new QualitySettings();
		NanoSpend.EnsureRoom( home, q, NanoSpend.CheckPrice( 0, 0 ), "a likeness check" );
		var parts = new List<object> { new { text = prompt } };
		foreach ( var p in pictures )
			parts.Add( new { inlineData = new { mimeType = "image/jpeg", data = Convert.ToBase64String( Jpeg( p, 1024 ) ) } } );
		var body = JsonSerializer.Serialize( new
		{
			contents = new[] { new { role = "user", parts } },
			generationConfig = new { responseMimeType = "application/json", temperature = 0.1 },
		} );
		var json = await Post( home, model, body, cancel );
		using var doc = JsonDocument.Parse( json );
		var root = doc.RootElement;
		if ( root.TryGetProperty( "error", out var error ) )
			throw new InvalidOperationException( "Google: " + (error.TryGetProperty( "message", out var m ) ? m.GetString() : error.ToString()) );
		var text = new StringBuilder();
		if ( root.TryGetProperty( "candidates", out var candidates ) )
			foreach ( var c in candidates.EnumerateArray() )
				if ( c.TryGetProperty( "content", out var content ) && content.TryGetProperty( "parts", out var ps ) )
					foreach ( var part in ps.EnumerateArray() )
						if ( part.TryGetProperty( "text", out var t ) && !(part.TryGetProperty( "thought", out var th ) && th.ValueKind == JsonValueKind.True) )
							text.Append( t.GetString() );
		var (input, output) = Usage( json );
		NanoSpend.Add( home, new SpendEntry { Kind = "check", Model = model, Cost = NanoSpend.CheckPrice( input, output ), InputTokens = input, OutputTokens = output, For = spendFor ?? "" } );
		return text.ToString();
	}

	/// <summary>Checks a key: lists the image models it can use (for the Settings "Check key" button).</summary>
	public static async Task<List<string>> ImageModels( string key, CancellationToken cancel ) =>
		(await AllModels( key, cancel ).ConfigureAwait( false )).Where( n => n.Contains( "image" ) || n.Contains( "banana" ) ).ToList();

	/// <summary>Every model the key can call (ids without "models/").</summary>
	public static async Task<List<string>> AllModels( string key, CancellationToken cancel )
	{
		using var client = Client( key );
		var names = new List<string>();
		string page = null;
		do
		{
			var url = $"{Endpoint}/models?pageSize=200" + (page is null ? "" : "&pageToken=" + Uri.EscapeDataString( page ));
			using var answer = await client.GetAsync( url, cancel ).ConfigureAwait( false );
			var json = await answer.Content.ReadAsStringAsync( cancel ).ConfigureAwait( false );
			using var doc = JsonDocument.Parse( json.TrimStart().StartsWith( '{' ) ? json : "{}" );
			if ( doc.RootElement.TryGetProperty( "error", out var error ) )
				throw new InvalidOperationException( "Google: " + (error.TryGetProperty( "message", out var m ) ? m.GetString() : error.ToString()) );
			if ( !answer.IsSuccessStatusCode )
				throw new InvalidOperationException( $"Google answered {(int)answer.StatusCode} {answer.ReasonPhrase}." );
			if ( doc.RootElement.TryGetProperty( "models", out var models ) )
				foreach ( var m in models.EnumerateArray() )
					if ( m.TryGetProperty( "name", out var n ) && n.GetString() is { } name )
						names.Add( name.Replace( "models/", "" ) );
			page = doc.RootElement.TryGetProperty( "nextPageToken", out var t ) ? t.GetString() : null;
		}
		while ( !string.IsNullOrEmpty( page ) );
		return names;
	}
}
