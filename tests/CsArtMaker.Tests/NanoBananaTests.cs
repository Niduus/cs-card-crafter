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

	static string Png( int w, int h, SKColor colour )
	{
		using var bmp = new SKBitmap( w, h );
		bmp.Erase( colour );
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
			Assert.Contains( result.Warnings, w => w.Contains( "Nano Banana Pro" ) );

			var call = Assert.Single( fake.Calls );
			Assert.Contains( "gemini-3-pro-image:generateContent", call.Request.RequestUri!.ToString() );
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
}
