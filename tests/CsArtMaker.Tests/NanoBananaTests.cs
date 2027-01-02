// Copyright (c) 2026 Niduus. All rights reserved.
using System.Net;
using System.Text;
using System.Text.Json;
using CsArtMaker.Characters;
using CsArtMaker.Engine;
using CsArtMaker.Imaging;
using SkiaSharp;
using Xunit;

namespace CsArtMaker.Tests;

public class NanoBananaTests
{
	sealed class FakeGoogle : HttpMessageHandler
	{
		public List<(HttpRequestMessage Request, string Body)> Calls { get; } = new();
		public Func<string> Answer { get; set; }

		protected override async Task<HttpResponseMessage> SendAsync( HttpRequestMessage request, CancellationToken cancel )
		{
			var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync( cancel );
			Calls.Add( (request, body) );
			return new HttpResponseMessage( HttpStatusCode.OK ) { Content = new StringContent( Answer(), Encoding.UTF8, "application/json" ) };
		}
	}

	static string Png( int w, int h, SKColor colour, bool hole = false )
	{
		using var bmp = new SKBitmap( new SKImageInfo( w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul ) );
		bmp.Erase( colour );
		if ( hole )
		{
			// A transparent border round an opaque figure, like a cut-out.
			for ( var y = 0; y < h; y++ )
				for ( var x = 0; x < w; x++ )
					if ( x < w / 4 || x >= w * 3 / 4 || y < h / 8 )
						bmp.SetPixel( x, y, SKColors.Transparent );
		}
		using var image = SKImage.FromBitmap( bmp );
		using var data = image.Encode( SKEncodedImageFormat.Png, 100 );
		return Convert.ToBase64String( data.ToArray() );
	}

	static string Answer( string b64 ) => JsonSerializer.Serialize( new
	{
		candidates = new[]
		{
			new
			{
				content = new
				{
					parts = new object[]
					{
						new { thought = true, inlineData = new { mimeType = "image/png", data = Png( 8, 8, SKColors.Red ) } },
						new { inlineData = new { mimeType = "image/png", data = b64 } },
					},
				},
				finishReason = "STOP",
			},
		},
	} );

	[Fact]
	public void ReadsTheFinalPictureAndExplainsRefusals()
	{
		var b64 = Png( 16, 12, SKColors.Blue );
		var images = NanoBanana.Images( Answer( b64 ) );
		Assert.Single( images );
		Assert.Equal( b64, Convert.ToBase64String( images[0] ) );

		var refused = Assert.Throws<InvalidOperationException>( () => NanoBanana.Images( "{\"promptFeedback\":{\"blockReason\":\"SAFETY\"}}" ) );
		Assert.Contains( "SAFETY", refused.Message );
		var error = Assert.Throws<InvalidOperationException>( () => NanoBanana.Images( "{\"error\":{\"code\":400,\"message\":\"API key not valid.\"}}" ) );
		Assert.Contains( "API key not valid", error.Message );
	}

	[Fact]
	public void PicksTheNearestAspect()
	{
		Assert.Equal( "3:2", NanoBanana.AspectFor( 768, 528 ) );
		Assert.Equal( "3:4", NanoBanana.AspectFor( 560, 768 ) );
		Assert.Equal( "1:1", NanoBanana.AspectFor( 512, 512 ) );
		Assert.Equal( "16:9", NanoBanana.AspectFor( 768, 432 ) );
	}

	[Fact]
	public void PlainWordsDropPromptWeights()
	{
		Assert.Equal( "soft oval face, crimson eyes", Studio.Plain( "(soft oval face:1.2), (crimson eyes:1.25)" ) );
	}

	[Fact]
	public async Task CreateSendsReferencesAndLocksToGoogle()
	{
		using var t = new TempHome();
		var settings = ArtSettings.Load( t.Home );
		settings.Quality.ArtModel = "nano";
		settings.Quality.NanoCheck = false;
		settings.Save( t.Home );
		NanoBanana.SaveKey( t.Home, "test-key-123" );
		Assert.True( NanoBanana.Active( t.Home ) );

		var studio = new Studio( t.Home );
		var sheet = new CharacterSheet
		{
			Id = "testnyx", Name = "Testnyx", Look = "black armour with lime-green veins, long silver hair",
			Never = new() { "purple armour" },
		};
		Directory.CreateDirectory( studio.Characters.RefsFolder( sheet.Id ) );
		foreach ( var (file, shows) in new[] { ("card.png", "card art, full body"), ("face.png", "face from card art, canonical face"), ("sword.png", "the sword up close") } )
		{
			using var bmp = new SKBitmap( 64, 64 );
			bmp.Erase( SKColors.Gray );
			Pictures.SavePng( bmp, Path.Combine( studio.Characters.RefsFolder( sheet.Id ), file ) );
			sheet.Refs.Add( new CharacterRef { File = file, Shows = shows } );
		}
		studio.Characters.Save( sheet );

		var fake = new FakeGoogle { Answer = () => Answer( Png( 96, 64, SKColors.Green ) ) };
		NanoBanana.Handler = fake;
		try
		{
			var result = await studio.Create( new CreateRequest { Description = "Testnyx standing proudly", Characters = new() { "Testnyx" }, Count = 1 }, null, CancellationToken.None );
			Assert.Single( result.Records );
			Assert.Equal( 96, result.Records[0].Width );
			Assert.Contains( result.Warnings, w => w.Contains( "Nano Banana" ) );
			Assert.Contains( result.Warnings, w => w.Contains( "This month:" ) );

			var call = Assert.Single( fake.Calls );
			Assert.Contains( "gemini-nano-banana-3:generateContent", call.Request.RequestUri!.ToString() );
			Assert.Equal( "test-key-123", call.Request.Headers.GetValues( "x-goog-api-key" ).Single() );
			using var doc = JsonDocument.Parse( call.Body );
			var parts = doc.RootElement.GetProperty( "contents" )[0].GetProperty( "parts" );
			var text = parts[0].GetProperty( "text" ).GetString()!;
			// No weapon asked for: the sword close-up stays home and the prompt says empty hands.
			Assert.Equal( 3, parts.GetArrayLength() );
			Assert.Contains( "1. Testnyx: face from card art", text );
			Assert.Contains( "NO weapon", text );
			Assert.Contains( "purple armour", text );
			Assert.Contains( "no text", text );
			Assert.EndsWith( CsArtMaker.Prompting.NanoRules.FinalCheck, text );
			Assert.Contains( "IDENTITY IS LOCKED", doc.RootElement.GetProperty( "systemInstruction" ).GetProperty( "parts" )[0].GetProperty( "text" ).GetString() );
			Assert.Equal( "image/jpeg", parts[1].GetProperty( "inlineData" ).GetProperty( "mimeType" ).GetString() );
			var config = doc.RootElement.GetProperty( "generationConfig" );
			Assert.Equal( "IMAGE", config.GetProperty( "responseModalities" )[0].GetString() );
			Assert.Equal( "2K", config.GetProperty( "imageConfig" ).GetProperty( "imageSize" ).GetString() );
		}
		finally
		{
			NanoBanana.Handler = null;
		}
	}

	[Fact]
	public void KeyIsForgotten()
	{
		using var t = new TempHome();
		NanoBanana.SaveKey( t.Home, "abc" );
		Assert.Equal( "abc", NanoBanana.Key( t.Home ) );
		NanoBanana.SaveKey( t.Home, "" );
		Assert.False( File.Exists( Path.Combine( t.Home.Root, "google-key.dat" ) ) );
	}

	[Fact]
	public async Task GroupScenesAreLayeredOneCharacterAtATime()
	{
		using var t = new TempHome();
		var settings = ArtSettings.Load( t.Home );
		settings.Quality.ArtModel = "nano";
		settings.Quality.NanoCheck = false;
		settings.Save( t.Home );
		NanoBanana.SaveKey( t.Home, "k" );
		var studio = new Studio( t.Home );
		foreach ( var name in new[] { "Alphaa", "Betaa" } )
		{
			var sheet = new CharacterSheet { Id = name.ToLowerInvariant(), Name = name, Look = name + " look" };
			Directory.CreateDirectory( studio.Characters.RefsFolder( sheet.Id ) );
			using var bmp = new SKBitmap( 32, 32 );
			bmp.Erase( SKColors.Gray );
			Pictures.SavePng( bmp, Path.Combine( studio.Characters.RefsFolder( sheet.Id ), "card.png" ) );
			sheet.Refs.Add( new CharacterRef { File = "card.png", Shows = "card art, full body" } );
			studio.Characters.Save( sheet );
		}
		var fake = new FakeGoogle();
		fake.Answer = () => fake.Calls.Last().Body.Contains( "TRANSPARENT" )
			? Answer( Png( 80, 160, SKColors.Orange, hole: true ) )
			: Answer( Png( 240, 160, SKColors.DarkBlue ) );
		NanoBanana.Handler = fake;
		try
		{
			var result = await studio.Create( new CreateRequest { Description = "Alphaa and Betaa on a cliff at dusk", Characters = new() { "Alphaa", "Betaa" }, Count = 1 }, null, CancellationToken.None );
			// Background, two transparent figures, one combined edge blend.
			Assert.Equal( 4, fake.Calls.Count );
			Assert.DoesNotContain( "TRANSPARENT", fake.Calls[0].Body );
			Assert.DoesNotContain( "Alphaa", fake.Calls[0].Body );
			Assert.Contains( "TRANSPARENT", fake.Calls[1].Body );
			Assert.Contains( "Alphaa", fake.Calls[1].Body );
			Assert.DoesNotContain( "Betaa", fake.Calls[1].Body );
			Assert.Contains( "Betaa", fake.Calls[2].Body );
			var final = Assert.Single( result.Records );
			Assert.Equal( "compose", final.Kind );
			var composed = studio.Library.List().First( x => x.Note.Contains( "-layers" ) );
			var layers = Path.Combine( Path.GetDirectoryName( studio.Library.PngPath( composed ) )!, composed.Id + "-layers" );
			Assert.Equal( new[] { "00-background.png", "01-alphaa.png", "02-betaa.png" }, Directory.GetFiles( layers ).Select( Path.GetFileName ).OrderBy( x => x ).ToArray() );
		}
		finally
		{
			NanoBanana.Handler = null;
		}
	}

	[Fact]
	public void TransparentAsksForIt()
	{
		Assert.Contains( "\"background\":\"TRANSPARENT\"", NanoBanana.Body( "x", Array.Empty<string>(), "3:4", "2K", true ) );
		Assert.DoesNotContain( "background", NanoBanana.Body( "x", Array.Empty<string>(), "3:4", "2K" ) );
	}

	static string Said( string text ) => JsonSerializer.Serialize( new
	{
		candidates = new[] { new { content = new { parts = new object[] { new { text } } }, finishReason = "STOP" } },
		usageMetadata = new { promptTokenCount = 3000, candidatesTokenCount = 200 },
	} );

	static string Verdict( int score, string difference ) =>
		Said( "```json\n" + JsonSerializer.Serialize( new { characters = new[] { new { name = "Testnyx", score, differences = difference is null ? Array.Empty<string>() : new[] { difference } } }, anatomy_ok = true, text_found = false, unasked_weapon = false } ) + "\n```" );

	static (TempHome Home, Studio Studio) OnlineHome( Action<QualitySettings> tweak = null )
	{
		var t = new TempHome();
		var settings = ArtSettings.Load( t.Home );
		settings.Quality.ArtModel = "nano";
		tweak?.Invoke( settings.Quality );
		settings.Save( t.Home );
		NanoBanana.SaveKey( t.Home, "k" );
		var studio = new Studio( t.Home );
		var sheet = new CharacterSheet { Id = "testnyx", Name = "Testnyx", Look = "black armour with lime-green veins" };
		Directory.CreateDirectory( studio.Characters.RefsFolder( sheet.Id ) );
		using var bmp = new SKBitmap( 48, 48 );
		bmp.Erase( SKColors.Gray );
		Pictures.SavePng( bmp, Path.Combine( studio.Characters.RefsFolder( sheet.Id ), "card.png" ) );
		sheet.Refs.Add( new CharacterRef { File = "card.png", Shows = "card art, full body" } );
		studio.Characters.Save( sheet );
		return (t, studio);
	}

	[Fact]
	public async Task DriftingPicturesArePaintedAgainWithTheFixes()
	{
		var (t, studio) = OnlineHome();
		using var _ = t;
		var fake = new FakeGoogle();
		var checks = 0;
		fake.Answer = () => fake.Calls.Last().Body.Contains( "\"IMAGE\"" )
			? Answer( Png( 64, 96, SKColors.Green ) )
			: ++checks == 1 ? Verdict( 55, "pauldrons must be smooth black domes, not spiked purple ones" ) : Verdict( 92, null );
		NanoBanana.Handler = fake;
		try
		{
			var result = await studio.Create( new CreateRequest { Description = "Testnyx standing", Characters = new() { "Testnyx" }, Count = 1 }, null, CancellationToken.None );
			Assert.Equal( 4, fake.Calls.Count );
			Assert.Contains( "gemini-flash-latest:generateContent", fake.Calls[1].Request.RequestUri!.ToString() );
			Assert.DoesNotContain( "CORRECTIONS", fake.Calls[0].Body );
			Assert.Contains( "CORRECTIONS", fake.Calls[2].Body );
			Assert.Contains( "smooth black domes", fake.Calls[2].Body );
			var kept = Assert.Single( result.Records );
			Assert.Contains( "likeness 92/100", kept.Note );
			Assert.Contains( studio.Library.List(), x => x.Kind == "drifted" && x.Note.Contains( "55" ) );
			var spend = NanoSpend.ThisMonth( t.Home );
			Assert.Equal( 2, spend.Count( x => x.Kind == "paint" ) );
			Assert.Equal( 2, spend.Count( x => x.Kind == "check" ) );
			Assert.Equal( 0.10, spend.Where( x => x.Kind == "paint" ).Sum( x => x.Cost ), 3 );
		}
		finally
		{
			NanoBanana.Handler = null;
		}
	}

	[Fact]
	public async Task RepaintsStopAtTheLimitAndKeepTheBest()
	{
		var (t, studio) = OnlineHome( q => q.NanoRetries = 1 );
		using var _ = t;
		var fake = new FakeGoogle();
		var checks = 0;
		fake.Answer = () => fake.Calls.Last().Body.Contains( "\"IMAGE\"" )
			? Answer( Png( 64, 96, SKColors.Green ) )
			: ++checks == 1 ? Verdict( 70, "eyes must be crimson" ) : Verdict( 40, "face is someone else" );
		NanoBanana.Handler = fake;
		try
		{
			var result = await studio.Create( new CreateRequest { Description = "Testnyx standing", Characters = new() { "Testnyx" }, Count = 1 }, null, CancellationToken.None );
			Assert.Equal( 4, fake.Calls.Count );
			Assert.Contains( "likeness 70/100", Assert.Single( result.Records ).Note );
			Assert.Contains( result.Warnings, w => w.Contains( "below the pass score" ) );
		}
		finally
		{
			NanoBanana.Handler = null;
		}
	}

	[Fact]
	public async Task TheMonthlyCapStopsBeforeSending()
	{
		var (t, studio) = OnlineHome( q => q.NanoMonthlyCap = 0.07 );
		using var _ = t;
		var fake = new FakeGoogle();
		fake.Answer = () => fake.Calls.Last().Body.Contains( "\"IMAGE\"" ) ? Answer( Png( 64, 96, SKColors.Green ) ) : Verdict( 30, "wrong armour" );
		NanoBanana.Handler = fake;
		try
		{
			// First picture fits; its repaint would pass the cap, so the first is kept.
			var result = await studio.Create( new CreateRequest { Description = "Testnyx standing", Characters = new() { "Testnyx" }, Count = 1 }, null, CancellationToken.None );
			Assert.Equal( 2, fake.Calls.Count );
			Assert.Single( result.Records );
			Assert.Contains( result.Warnings, w => w.Contains( "monthly cap" ) );
			// A batch stops at the cap and keeps what it has; the next picture would pass the cap: nothing is sent at all.
			await Assert.ThrowsAsync<SpendCapException>( () => studio.Create( new CreateRequest { Description = "Testnyx", Characters = new() { "Testnyx" }, Count = 1 }, null, CancellationToken.None ) );
			Assert.Equal( 2, fake.Calls.Count );
		}
		finally
		{
			NanoBanana.Handler = null;
		}
	}

	[Fact]
	public async Task OnlineSheetViewsThatPassBecomeReferences()
	{
		var (t, studio) = OnlineHome();
		using var _ = t;
		var fake = new FakeGoogle();
		fake.Answer = () => fake.Calls.Last().Body.Contains( "\"IMAGE\"" ) ? Answer( Png( 64, 96, SKColors.Green ) ) : Verdict( 90, null );
		NanoBanana.Handler = fake;
		try
		{
			var result = await studio.MakeSheet( new SheetRequest { Character = "Testnyx", Views = new() { "front" } }, null, CancellationToken.None );
			Assert.Equal( 2, fake.Calls.Count );
			Assert.Contains( "design sheet", fake.Calls[0].Body );
			Assert.Equal( "sheet", Assert.Single( result.Records ).Kind );
			Assert.Equal( 2, studio.Characters.Find( "Testnyx" ).Refs.Count );
		}
		finally
		{
			NanoBanana.Handler = null;
		}
	}

	[Fact]
	public void CheckAnswersAreReadLeniently()
	{
		var report = NanoCheck.Parse( "Here you go:\n```json\n{\"characters\":[{\"name\":\"A\",\"score\":\"72\",\"differences\":[\"hair must be silver\"]}],\"anatomy_ok\":false}\n```" );
		Assert.NotNull( report );
		Assert.Equal( 57, report.Score );
		Assert.Contains( report.Fixes(), f => f.Contains( "silver" ) );
		Assert.Null( NanoCheck.Parse( "sorry, I can't" ) );
		Assert.Equal( 0.05, NanoSpend.PicturePrice( "gemini-nano-banana-3", "2K" ) );
		Assert.Equal( 0.2, NanoSpend.PicturePrice( "gemini-nano-banana-3", "2K", 0.2 ) );
	}
}
