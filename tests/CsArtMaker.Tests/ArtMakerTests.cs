// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.Json.Nodes;
using CsArtMaker;
using CsArtMaker.Characters;
using CsArtMaker.Engine;
using CsArtMaker.Imaging;
using CsArtMaker.Mcp;
using CsArtMaker.Prompting;
using CsArtMaker.Setup;
using SkiaSharp;
using Xunit;

namespace CsArtMaker.Tests;

public sealed class TempHome : IDisposable
{
	public string Root { get; } = Path.Combine( Path.GetTempPath(), "artmaker-test-" + Guid.NewGuid().ToString( "N" ) );
	public ArtHome Home { get; }
	public TempHome() => Home = new ArtHome( Root );
	public void Dispose()
	{
		try { Directory.Delete( Root, true ); } catch ( Exception ) { }
	}
}

public class CharacterTests
{
	[Fact]
	public void StarterSheetsShipWithSwordRules()
	{
		using var t = new TempHome();
		var all = new CharacterStore( t.Home ).All();
		foreach ( var id in new[] { "nyxara", "all-inspiring-nyxara", "yharim", "yharim-inspired-defender", "yharon", "luminous", "sin" } )
			Assert.Contains( all, s => s.Id == id );
		foreach ( var id in new[] { "nyxara", "all-inspiring-nyxara", "yharim", "yharim-inspired-defender" } )
			Assert.Contains( all.First( s => s.Id == id ).Must, m => m.Contains( "sword", StringComparison.OrdinalIgnoreCase ) || m.Contains( "falchion", StringComparison.OrdinalIgnoreCase ) );
	}

	[Fact]
	public void MentionedPrefersTheLongestName()
	{
		using var t = new TempHome();
		var all = new CharacterStore( t.Home ).All();
		var found = PromptBuilder.Mentioned( "The All-Inspiring Nyxara duels Sin", all ).Select( s => s.Id ).ToList();
		Assert.Contains( "all-inspiring-nyxara", found );
		Assert.Contains( "sin", found );
		Assert.DoesNotContain( "nyxara", found );
	}

	[Fact]
	public void PromptPutsSceneFirstAndNeverRulesInTheNegative()
	{
		using var t = new TempHome();
		var store = new CharacterStore( t.Home );
		var luminous = store.Find( "Luminous" );
		var built = PromptBuilder.Build( "Luminous fighting Sin, Sin wins", "Spectre", new[] { luminous }, new StyleRules() );
		Assert.StartsWith( "Luminous fighting Sin, Sin wins", built.Positive );
		Assert.Contains( "scythe", built.Positive );
		Assert.Contains( "sword", built.Negative );
	}

	[Fact]
	public void NotesAreKeptAndUsed()
	{
		using var t = new TempHome();
		var store = new CharacterStore( t.Home );
		var sin = store.Find( "sin" );
		store.AddNote( sin, new Note { Text = "horns curve back", AddWords = "curved back horns", AvoidWords = "straight horns" } );
		var again = new CharacterStore( t.Home ).Find( "sin" );
		Assert.Contains( again.Notes, n => n.Text == "horns curve back" );
		var built = PromptBuilder.Build( "Sin on a throne", "", new[] { again }, new StyleRules() );
		Assert.Contains( "curved back horns", built.Positive );
		Assert.Contains( "straight horns", built.Negative );
	}
}

public class EngineScriptTests
{
	static GenerateJob Job()
	{
		var job = new GenerateJob { Prompt = "a \"knight\"", NegativePrompt = "text", Seeds = new() { 1, 2 }, OutputPattern = "out/%03d.png" };
		return job;
	}

	[Fact]
	public void PlainScriptHasNoOptionalParts()
	{
		using var t = new TempHome();
		var job = Job();
		job.Normalize();
		var script = DglWriter.Write( job, t.Home );
		Assert.StartsWith( "# version:", script );
		Assert.Contains( "\\u0022knight\\u0022", script );
		Assert.DoesNotContain( "controlnet::", script );
		Assert.DoesNotContain( "ip_adapter::", script );
		Assert.DoesNotContain( "denoise_mask =", script );
		Assert.Contains( "seeds = [1, 2]", script );
	}

	[Fact]
	public void EverythingTurnsOnItsParts()
	{
		using var t = new TempHome();
		var job = Job();
		job.Draft = true;
		job.InitImage = "a.png";
		job.MaskImage = "m.png";
		job.Guide = GuideKind.Pose;
		job.GuideImage = "g.png";
		job.References.Add( new Reference( "r.png", 0.4 ) );
		job.Loras.Add( new LoraUse( "l.safetensors", 0.8 ) );
		job.TiledVae = true;
		job.Normalize();
		var script = DglWriter.Write( job, t.Home );
		Assert.Contains( "controlnet::apply", script );
		Assert.Contains( "ip_adapter::apply", script );
		Assert.Contains( "denoise_mask", script );
		Assert.Contains( "lcm-lora-sdv1-5", script );
		Assert.Contains( "tiling", script );
		Assert.Equal( 0, job.Width % 8 );
		Assert.Equal( 0, job.Height % 8 );
	}

	[Fact]
	public void MissingListsTheModelsAJobNeeds()
	{
		using var t = new TempHome();
		var job = Job();
		job.Guide = GuideKind.Canny;
		job.GuideImage = "g.png";
		job.References.Add( new Reference( "r.png" ) );
		var missing = DglWriter.Missing( job, t.Home ).Select( m => m.Id ).ToList();
		Assert.Contains( ModelCatalog.Checkpoint, missing );
		Assert.Contains( ModelCatalog.ControlCanny, missing );
		Assert.Contains( ModelCatalog.IpAdapter, missing );
		Assert.Contains( ModelCatalog.ClipVision, missing );
	}
}

public class PictureTests
{
	[Fact]
	public void CardFrameKeepsTheCardArtShape()
	{
		var box = Pictures.AspectBox( 1536, 1024, Pictures.CardArtAspect );
		Assert.InRange( (double)box.Width / box.Height, Pictures.CardArtAspect - 0.01, Pictures.CardArtAspect + 0.01 );
		var zoomed = Pictures.AspectBox( 1536, 1024, Pictures.CardArtAspect, 1.0, 1.0, 2.0 );
		Assert.Equal( 1536, zoomed.X + zoomed.Width );
		Assert.Equal( 1024, zoomed.Y + zoomed.Height );
	}

	[Fact]
	public void FixOnlyChangesTheMaskedArea()
	{
		using var original = Pictures.Blank( 100, 100, SKColors.Red );
		using var repainted = Pictures.Blank( 100, 100, SKColors.Blue );
		using var mask = Drawings.Mask( 100, 100, new[] { new Shape { Kind = "rect", Points = new() { 40, 40, 20, 20 } } } );
		using var result = Pictures.KeepOutsideMask( original, repainted, mask, 2 );
		Assert.Equal( SKColors.Red, result.GetPixel( 5, 5 ) );
		Assert.Equal( SKColors.Blue, result.GetPixel( 50, 50 ) );
	}
}

public class ClaudeConnectTests
{
	[Fact]
	public void ConnectKeepsOtherServersAndBacksUp()
	{
		using var t = new TempHome();
		Directory.CreateDirectory( t.Root );
		var config = Path.Combine( t.Root, "claude_desktop_config.json" );
		File.WriteAllText( config, "{ \"mcpServers\": { \"ahziael\": { \"command\": \"x.exe\" } }, \"other\": 1 }" );
		var helper = Path.Combine( t.Root, "CSArtMakerMcp.exe" );
		var backup = ClaudeConnect.Connect( helper, t.Root, config );
		Assert.True( File.Exists( backup ) );
		var root = JsonNode.Parse( File.ReadAllText( config ) )!;
		Assert.Equal( "x.exe", root["mcpServers"]!["ahziael"]!["command"]!.GetValue<string>() );
		Assert.Equal( 1, root["other"]!.GetValue<int>() );
		Assert.True( ClaudeConnect.IsConnected( helper, config ) );
	}
}

public class HelperTests
{
	[Fact]
	public async Task HelperAnswersInitializeAndListsTools()
	{
		using var t = new TempHome();
		var output = new StringWriter();
		var server = new McpServer( new ArtTools( new Studio( t.Home ) ), output, "0.1.0" );
		var input = new StringReader(
			"{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{},\"clientInfo\":{\"name\":\"t\",\"version\":\"1\"}}}\n" +
			"{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}\n" +
			"{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"list_characters\",\"arguments\":{}}}\n" );
		await server.Run( input, CancellationToken.None );
		for ( var wait = 0; wait < 100 && output.ToString().Split( '\n', StringSplitOptions.RemoveEmptyEntries ).Length < 3; wait++ )
			await Task.Delay( 50 );
		var replies = output.ToString().Split( '\n', StringSplitOptions.RemoveEmptyEntries ).Select( l => JsonNode.Parse( l )! ).ToDictionary( n => n["id"]!.GetValue<int>() );
		Assert.Equal( "2025-06-18", replies[1]["result"]!["protocolVersion"]!.GetValue<string>() );
		var tools = replies[2]["result"]!["tools"]!.AsArray().Select( x => x!["name"]!.GetValue<string>() ).ToList();
		Assert.Contains( "create", tools );
		Assert.Contains( "fix", tools );
		Assert.Contains( "add_note", tools );
		Assert.Contains( "Nyxara", replies[3]["result"]!.ToJsonString() );
	}
}

public class FinishingTests
{
	[Fact]
	public void TilesCoverThePictureWithEqualSizes()
	{
		var boxes = Tiles.Boxes( 1536, 1056, 768, 128 );
		Assert.All( boxes, b => { Assert.Equal( 768, b.Width ); Assert.Equal( 768, b.Height ); } );
		Assert.Contains( boxes, b => b.X + b.Width == 1536 && b.Y + b.Height == 1056 );
		Assert.Equal( 6, boxes.Count );
		var small = Tiles.Boxes( 704, 488, 768, 128 );
		Assert.Equal( 2, small.Count );
		Assert.Equal( 704, small[0].Width );
		Assert.Contains( small, b => b.Y + b.Height == 488 );
	}

	[Theory]
	[InlineData( 1080, 760, 640, 96 )]
	[InlineData( 1250, 830, 680, 96 )]
	[InlineData( 900, 600, 640, 96 )]
	[InlineData( 2304, 1536, 640, 96 )]
	public void TilesAreAlwaysMultiplesOf64( int w, int h, int tile, int overlap )
	{
		// The engine stops with "latent shape does not match the diffusion model" otherwise.
		var boxes = Tiles.Boxes( w, h, tile, overlap );
		Assert.All( boxes, b => { Assert.Equal( 0, b.Width % 64 ); Assert.Equal( 0, b.Height % 64 ); } );
		Assert.Contains( boxes, b => b.X + b.Width == w && b.Y + b.Height == h );
		Assert.Contains( boxes, b => b.X == 0 && b.Y == 0 );
	}

	[Fact]
	public void BlendingUnchangedTilesKeepsThePicture()
	{
		using var picture = Pictures.Blank( 300, 200, new SKColor( 40, 120, 200 ) );
		var boxes = Tiles.Boxes( 300, 200, 160, 48 );
		var tiles = boxes.Select( b => Pictures.Crop( picture, b ) ).ToList();
		using var result = Tiles.Blend( picture, boxes, tiles, 48 );
		Assert.Equal( new SKColor( 40, 120, 200 ), result.GetPixel( 150, 100 ) );
		Assert.Equal( new SKColor( 40, 120, 200 ), result.GetPixel( 0, 0 ) );
		foreach ( var t in tiles ) t.Dispose();
	}

	[Fact]
	public void HighDetailIsTheDefaultAndReachesCardArtSize()
	{
		using var t = new TempHome();
		var q = ArtSettings.Load( t.Home ).Quality;
		Assert.Equal( QualitySettings.HighDetail, q.Name );
		var (w, h) = q.SizeFor( "card" );
		Assert.Equal( 768, w );
		Assert.True( w * q.Scale >= 1536 );
		Assert.True( q.FinishNew );
		Assert.True( QualitySettings.Preset( QualitySettings.Maximum ).EstimateSeconds( 60 ) > q.EstimateSeconds( 60 ) );
	}

	[Fact]
	public void DetailPassScriptRepaintsEveryTile()
	{
		using var t = new TempHome();
		var job = new GenerateJob { Prompt = "p", TileInputs = new() { "a.png", "b.png" }, TileGuide = true, Width = 768, Height = 768, Strength = 0.35, Attention = "flash" };
		var script = DglWriter.Write( job, t.Home );
		Assert.Contains( "tiles = [\"a.png\", \"b.png\"]", script );
		Assert.Contains( "map(tiles", script );
		Assert.Contains( "control_v11f1e_sd15_tile", script );
		Assert.Contains( "attn_type = \"flash\"", script );
		Assert.Equal( 2, job.ImageCount );
		Assert.Contains( ModelCatalog.ControlTile, DglWriter.Missing( job, t.Home ).Select( m => m.Id ) );
	}
}

public class ReleaseThreeTests
{
	static string WriteSafetensors( string dir, params string[] names )
	{
		var header = "{" + string.Join( ",", names.Select( n => $"\"{n}\":{{\"dtype\":\"F16\",\"shape\":[1],\"data_offsets\":[0,2]}}" ) ) + "}";
		var bytes = System.Text.Encoding.UTF8.GetBytes( header );
		var path = Path.Combine( dir, Guid.NewGuid().ToString( "N" ) + ".safetensors" );
		using var f = File.Create( path );
		f.Write( BitConverter.GetBytes( (long)bytes.Length ) );
		f.Write( bytes );
		f.Write( new byte[2] );
		return path;
	}

	[Fact]
	public void LcmStyleLoraIsUnetOnly()
	{
		using var t = new TempHome();
		Directory.CreateDirectory( t.Root );
		var unetOnly = WriteSafetensors( t.Root, "lora_unet_down_blocks_0_attentions_0.lora_down.weight" );
		var withText = WriteSafetensors( t.Root, "lora_unet_x.lora_down.weight", "lora_te_text_model_encoder_layers_0.lora_down.weight" );
		Assert.False( LoraInfo.HasTextEncoder( unetOnly ) );
		Assert.True( LoraInfo.HasTextEncoder( withText ) );
	}

	[Fact]
	public void DraftNeverAppliesLcmToTheTextReader()
	{
		using var t = new TempHome();
		var job = new GenerateJob { Prompt = "a knight", Draft = true, Seeds = new() { 1 }, OutputPattern = "/tmp/x/%03d.png" };
		job.Normalize();
		var dgl = DglWriter.Write( job, t.Home );
		Assert.Contains( "lcm-lora", dgl );
		Assert.DoesNotContain( "apply_lora(base_text", dgl );
	}

	[Fact]
	public void FinalSizeSetsTheScale()
	{
		var q = QualitySettings.Preset( QualitySettings.HighDetail );
		q.BaseSize = 768;
		q.FinalSize = 2048;
		q = q.Clamped();
		Assert.Equal( 2048.0 / 768, q.Scale, 3 );
		q.FinalSize = 9000;
		Assert.Equal( 3072, q.Clamped().FinalSize );
		Assert.True( QualitySettings.Preset( QualitySettings.HighDetail ).TileSize <= 640 );
	}

	[Fact]
	public void TrackerTextShowsStepSpeedAndTimeLeft()
	{
		var p = new EngineProgress { Stage = "Adding detail", Step = 5, Steps = 14, Image = 2, Images = 6, SecondsPerStep = 2.4, Overall = 0.5, Elapsed = 120 };
		var text = ProgressText.Describe( p );
		Assert.Contains( "tile 2 of 6", text );
		Assert.Contains( "step 5/14", text );
		Assert.Contains( "2.4 s/step", text );
		Assert.Contains( "50% done", text );
		Assert.Contains( "about 2:00 left", text );
		Assert.Contains( "about 0:30 left", ProgressText.Describe( p, 30 ) );
	}

	[Fact]
	public void JobPlanReportsTheWholeJob()
	{
		var seen = new List<EngineProgress>();
		var plan = new JobPlan( new SyncProgress( seen.Add ), 100 );
		plan.Stage( "Painting", 40 ).Report( new EngineProgress { Step = 10, Steps = 10, Image = 1, Images = 1 } );
		plan.Stage( "Adding detail", 60 ).Report( new EngineProgress { Step = 5, Steps = 10, Image = 1, Images = 1 } );
		Assert.Equal( 0.4, seen[0].Overall, 3 );
		Assert.Equal( 0.7, seen[1].Overall, 3 );
		Assert.Equal( "Adding detail", seen[1].Stage );
	}

	[Fact]
	public void SheetViewsAndCutoutModelAreKnown()
	{
		Assert.NotNull( SheetViews.Get( "front" ) );
		Assert.NotNull( SheetViews.Get( "Weapon close-up" ) );
		Assert.Contains( "plain", SheetViews.Backdrop );
		Assert.EndsWith( ".onnx", ModelCatalog.Get( ModelCatalog.Cutout ).File );
		Assert.Contains( "(watermark", MasteryStyles.HouseAvoid );
	}

	sealed class SyncProgress( Action<EngineProgress> report ) : IProgress<EngineProgress>
	{
		public void Report( EngineProgress value ) => report( value );
	}
}

public class CutInTests
{
	static SKBitmap Figure()
	{
		var bmp = new SKBitmap( 200, 400, SKColorType.Rgba8888, SKAlphaType.Premul );
		using var canvas = new SKCanvas( bmp );
		canvas.Clear( SKColors.Transparent );
		using var paint = new SKPaint { Color = SKColors.Red };
		canvas.DrawOval( 100, 200, 60, 180, paint );
		return bmp;
	}

	[Fact]
	public void RendersEveryFrameWithTheCharacterLanded()
	{
		using var renderer = new CsArtMaker.Video.CutInRenderer( new CsArtMaker.Video.CutInSpec { Subject = Figure(), Mastery = "Fire", Title = "Test", Width = 320, Height = 180, Fps = 10, Seconds = 2 } );
		Assert.Equal( 20, renderer.FrameCount );
		using var frame = new SKBitmap( 320, 180, SKColorType.Rgba8888, SKAlphaType.Premul );
		renderer.Render( 12, frame );
		// Landed character (red) near 38% across, and an opaque frame.
		var px = frame.GetPixel( (int)(320 * 0.38), 120 );
		Assert.True( px.Red > 150 && px.Green < 120, $"got {px}" );
		Assert.Equal( 255, frame.GetPixel( 5, 90 ).Alpha );
	}

	[Fact]
	public void TransparentClipsLeaveTheBackgroundClear()
	{
		using var renderer = new CsArtMaker.Video.CutInRenderer( new CsArtMaker.Video.CutInSpec { Subject = Figure(), Mastery = "Ice", Width = 320, Height = 180, Fps = 10, Seconds = 2, Transparent = true, Intensity = 0 } );
		using var frame = new SKBitmap( 320, 180, SKColorType.Rgba8888, SKAlphaType.Premul );
		renderer.Render( 15, frame );
		Assert.True( frame.GetPixel( 318, 2 ).Alpha < 40 );
	}

	[Fact]
	public void EveryMasteryHasItsOwnLook()
	{
		var names = new[] { "Ice", "Fire", "Storm", "Myth", "Life", "Death", "Balance", "Shadow", "Embraced", "Spectre", "Crimson", "Light", "Darkness", "Masterless" };
		Assert.Equal( names.Length, names.Select( n => CsArtMaker.Video.CutInRenderer.LookFor( n ).Main ).Distinct().Count() );
		Assert.Equal( CsArtMaker.Video.CutInRenderer.LookFor( "Light" ), CsArtMaker.Video.CutInRenderer.LookFor( "Sun" ) );
	}
}

public class SheetFromArtTests
{
	[Fact]
	public void FrontKeepsTheArtAndBackRedrawsMore()
	{
		Assert.True( Studio.SheetStart( "front" ).Strength < Studio.SheetStart( "back" ).Strength );
		Assert.True( Studio.SheetStart( "front" ).Outline > 0 );
		Assert.Equal( 0, Studio.SheetStart( "back" ).Outline );
	}

	[Fact]
	public void FaceCropCentresOnTheThickestColumn()
	{
		// A figure: thin "hilt" at the far right reaching higher, and a thick "head" on the left.
		using var figure = new SKBitmap( 400, 400, SKColorType.Rgba8888, SKAlphaType.Premul );
		using ( var canvas = new SKCanvas( figure ) )
		{
			canvas.Clear( SKColors.Transparent );
			using var red = new SKPaint { Color = SKColors.Red };
			using var blue = new SKPaint { Color = SKColors.Blue };
			canvas.DrawRect( 60, 20, 90, 380, red );
			canvas.DrawRect( 380, 0, 8, 200, blue );
		}
		using var face = Studio.SheetCanvas( figure, (0, 0.36), 256, 256, square: true );
		var centre = face.GetPixel( 128, 128 );
		Assert.True( centre.Red > 200 && centre.Blue < 60, $"got {centre}" );
	}
}

public class TrainingTests
{
	[Fact]
	public void SwordCloseUpsAreNotCroppedIntoFaces()
	{
		Assert.True( CsArtMaker.Training.TrainingSet.IsCloseUp( "Nyxara's sword up close" ) );
		Assert.True( CsArtMaker.Training.TrainingSet.IsCloseUp( "Yharim's blade" ) );
		Assert.False( CsArtMaker.Training.TrainingSet.IsCloseUp( "Nyxara full body" ) );
		Assert.False( CsArtMaker.Training.TrainingSet.IsCloseUp( "" ) );
	}

	[Fact]
	public void TriggerAndClassComeFromTheSheet()
	{
		var nyx = new CharacterSheet { Id = "nyxara", Name = "Nyxara the Maledictus", Look = "young woman knight, long silver-white hair" };
		var yharon = new CharacterSheet { Id = "yharon", Name = "Yharon", Look = "majestic pearl-white dragon" };
		Assert.Equal( "csnyxara", CsArtMaker.Training.TrainingSet.TriggerFor( nyx ) );
		Assert.Equal( "woman", CsArtMaker.Training.TrainingSet.ClassFor( nyx ) );
		Assert.Equal( "dragon", CsArtMaker.Training.TrainingSet.ClassFor( yharon ) );
	}

	[Fact]
	public void TrainedLoraPutsItsTriggerInThePrompt()
	{
		using var t = new TempHome();
		Directory.CreateDirectory( t.Root );
		var lora = Path.Combine( t.Root, "x.safetensors" );
		File.WriteAllText( lora, "x" );
		var sheet = new CharacterSheet { Name = "Sin", Look = "dark angel", Lora = lora, LoraTrigger = "cssin" };
		var built = PromptBuilder.Build( "Sin standing", "", new[] { sheet }, null );
		Assert.Contains( "cssin Sin: dark angel", built.Positive );
	}

	[Fact]
	public void TrainerScriptsShipInsideTheApp()
	{
		var names = typeof( CsArtMaker.Training.LocalTrainer ).Assembly.GetManifestResourceNames();
		Assert.Contains( "CsArtMaker.Training.train_lora.py", names );
		Assert.Contains( "CsArtMaker.Training.run_local.py", names );
	}
}

public class DesignSheetTests
{
	[Fact]
	public void PartsAndPaletteRoundTrip()
	{
		var parts = CsArtMaker.Characters.DesignSheet.ParseParts( "Dome guard pauldrons: Hemispherical black dome; Curse veins\nSword (weapon): Broad black blade\n" );
		Assert.Equal( 2, parts.Count );
		Assert.Equal( "armour", parts[0].Group );
		Assert.Equal( 2, parts[0].Notes.Count );
		Assert.Equal( "weapon", parts[1].Group );
		var again = CsArtMaker.Characters.DesignSheet.ParseParts( CsArtMaker.Characters.DesignSheet.WriteParts( parts ) );
		Assert.Equal( "Sword", again[1].Name );
		var palette = CsArtMaker.Characters.DesignSheet.ParsePalette( "Lime-green #8fc020\nnot a colour\nPurple #4A1FCC" );
		Assert.Equal( 2, palette.Count );
		Assert.Equal( "#8FC020", palette[0].Hex );
	}

	[Fact]
	public void RendersTheHouseFormatFromReferences()
	{
		var root = Path.Combine( Path.GetTempPath(), "csart-design-" + Guid.NewGuid().ToString( "N" ) );
		try
		{
			var home = new CsArtMaker.ArtHome( root );
			var store = new CsArtMaker.Characters.CharacterStore( home );
			var sheet = new CsArtMaker.Characters.CharacterSheet { Id = "tester", Name = "Tester", Status = "Approved" };
			store.Save( sheet );
			var src = Path.Combine( root, "src.png" );
			using ( var bmp = new SkiaSharp.SKBitmap( 200, 400 ) )
			{
				bmp.Erase( new SkiaSharp.SKColor( 200, 40, 40 ) );
				CsArtMaker.Imaging.Pictures.SavePng( bmp, src );
			}
			store.AddRef( sheet, src, null, "Tester full body, front view", false );
			store.AddRef( sheet, src, null, "Tester's gauntlets up close", false );
			sheet.Parts = CsArtMaker.Characters.DesignSheet.ParseParts( "Gauntlets: Black plate\nSword (weapon): Long" );
			sheet.Palette = CsArtMaker.Characters.DesignSheet.ParsePalette( "Red #C82828" );
			Assert.Same( sheet.Refs[1], CsArtMaker.Characters.DesignSheet.PartRef( sheet, sheet.Parts[0] ) );
			using var picture = CsArtMaker.Characters.DesignSheet.Render( sheet, store );
			Assert.Equal( 1536, picture.Width );
			Assert.Equal( 1024, picture.Height );
			// No weapon: the palette runs along the bottom and the parts end above it (nothing drawn over them).
			sheet.Parts = CsArtMaker.Characters.DesignSheet.ParseParts( "Gauntlets: Black plate\nTail: Curled\nWings: Big\nHorns: White\nClaws: White\nEyes (body): Blue" );
			using var noWeapon = CsArtMaker.Characters.DesignSheet.Render( sheet, store );
			if ( Environment.GetEnvironmentVariable( "CSART_SHEET_OUT" ) is { Length: > 0 } outPath )
				CsArtMaker.Imaging.Pictures.SavePng( noWeapon, outPath );
			// The gauntlet picture (red) shows in the first part row, and the palette strip sits below the parts.
			Assert.True( noWeapon.GetPixel( 480, 630 ).Red > 150 && noWeapon.GetPixel( 480, 630 ).Green < 80 );
			Assert.True( noWeapon.GetPixel( 768, 958 ).Red > 150 );
			Assert.True( noWeapon.GetPixel( 480, 850 ).Red < 100 );
		}
		finally
		{
			try { Directory.Delete( root, true ); } catch ( Exception ) { }
		}
	}
}

public class WeaponStampTests
{
	static SKBitmap Sword()
	{
		// A vertical sword on a transparent background: wide crossguard near the top (hilt), thin blade down to the tip.
		var b = new SKBitmap( new SKImageInfo( 60, 200, SKColorType.Rgba8888, SKAlphaType.Premul ) );
		using var c = new SKCanvas( b );
		c.Clear( SKColors.Transparent );
		using var p = new SKPaint { Color = new SKColor( 200, 30, 220 ) };
		c.DrawRect( 26, 0, 8, 30, p );   // grip
		c.DrawRect( 0, 30, 60, 10, p );  // crossguard
		c.DrawRect( 24, 40, 12, 160, p ); // blade
		return b;
	}

	[Fact]
	public void FindsHiltAtTheWideEnd()
	{
		using var sword = Sword();
		var (hilt, tip) = WeaponStamp.Axis( sword );
		Assert.True( hilt.Y < 20, $"hilt {hilt}" );
		Assert.True( tip.Y > 180, $"tip {tip}" );
	}

	[Fact]
	public void PlacesTheWeaponExactlyAndKeepsHands()
	{
		using var sword = Sword();
		using var picture = Pictures.Blank( 300, 300, new SKColor( 20, 40, 60 ) );
		var (hilt, tip) = WeaponStamp.Axis( sword );
		var fit = WeaponStamp.Fit( hilt, tip, new SKPoint( 150, 50 ) - new SKPoint( 0, 0 ), new SKPoint( 150, 50 + (tip.Y - hilt.Y) ) );
		var (placed, mask) = WeaponStamp.Place( picture, sword, fit, 0, new[] { new Box( 0, 0, 300, 60 ) } );
		using ( placed )
		using ( mask )
		{
			// Mid-blade: exact reference colour. Inside the kept box: the picture as it was.
			Assert.Equal( new SKColor( 200, 30, 220 ), placed.GetPixel( 150, 150 ) );
			Assert.Equal( new SKColor( 20, 40, 60 ), placed.GetPixel( 150, 52 ) );
			using var seam = WeaponStamp.Seam( mask );
			Assert.Equal( 0, seam.GetPixel( 150, 150 ).Red );
			Assert.True( seam.GetPixel( 150 - 6 - 2, 150 ).Red > 0 || seam.GetPixel( 150 - 8, 150 ).Red > 0 );
		}
	}

	[Fact]
	public void PerspectiveFitLandsHiltAndTip()
	{
		var m = WeaponStamp.Fit( new SKPoint( 30, 10 ), new SKPoint( 30, 190 ), new SKPoint( 100, 100 ), new SKPoint( 250, 180 ), 0.6 );
		var h = m.MapPoint( new SKPoint( 30, 10 ) );
		var t = m.MapPoint( new SKPoint( 30, 190 ) );
		Assert.InRange( h.X, 99.5f, 100.5f ); Assert.InRange( h.Y, 99.5f, 100.5f );
		Assert.InRange( t.X, 249.5f, 250.5f ); Assert.InRange( t.Y, 179.5f, 180.5f );
	}

	[Theory]
	[InlineData( 488, 512 )]
	[InlineData( 704, 704 )]
	[InlineData( 424, 448 )]
	public void EngineSizesAlignTo64( int size, int expected ) => Assert.Equal( expected, CsArtMaker.Engine.DglWriter.Align( size ) );
}

public class CleanUpAndGroupTests
{
	[Fact]
	public void WeaponCloseUpsAreLeftOutOfTraining()
	{
		Assert.True( CsArtMaker.Training.TrainingSet.IsWeapon( "Nyxara's sword up close, full blade" ) );
		Assert.True( CsArtMaker.Training.TrainingSet.IsWeapon( "Nyxara's sword hilt up close" ) );
		Assert.False( CsArtMaker.Training.TrainingSet.IsWeapon( "card art: Nyxara the Maledictus" ) );
		Assert.False( CsArtMaker.Training.TrainingSet.IsWeapon( "Nyxara full body, front view, design sheet" ) );
		Assert.False( CsArtMaker.Training.TrainingSet.IsWeapon( "dome guard pauldron up close" ) );
	}

	[Fact]
	public void TextBoxesAreFoundGroupedAndLineShaped()
	{
		// A 100x40 map with one bright "word" strip.
		var prob = new float[100 * 40];
		for ( var y = 18; y < 24; y++ )
			for ( var x = 20; x < 70; x++ )
				prob[y * 100 + x] = 0.9f;
		var boxes = TextDetector.Boxes( prob, 100, 40, 0.3f, 0.6f );
		Assert.Single( boxes );
		Assert.True( boxes[0].X < 20 && boxes[0].Right > 70 );
		Assert.True( TextDetector.LineShaped( new Box( 0, 0, 160, 25 ), 1536, 1024 ) );
		Assert.False( TextDetector.LineShaped( new Box( 0, 0, 311, 281 ), 1536, 1024 ) );
		Assert.False( TextDetector.LineShaped( new Box( 0, 0, 36, 19 ), 1536, 1024 ) );
		var groups = TextDetector.Groups( new List<Box> { new( 10, 10, 50, 20 ), new( 70, 12, 40, 20 ), new( 900, 900, 60, 20 ) }, 48, 420 );
		Assert.Equal( 2, groups.Count );
	}

	[Fact]
	public void PopKeepsSizeAndDesign()
	{
		using var pic = Pictures.Blank( 200, 120, new SKColor( 80, 60, 120 ) );
		using var popped = Polish.Apply( pic, 0.5 );
		Assert.Equal( 200, popped.Width );
		Assert.Equal( 120, popped.Height );
		var c = popped.GetPixel( 100, 60 );
		Assert.InRange( c.Red, 60, 110 );
	}

	[Fact]
	public void GroupScenesGetOneStandingFigureEach()
	{
		var f = Drawings.Standing( 0, 384, 528 );
		Assert.InRange( f.Joints["nose"][0], 150, 234 );
		Assert.True( f.Joints["left_ankle"][1] > f.Joints["left_knee"][1] );
	}
}

public class DirectionsTests
{
	static CharacterSheet Nyxara() => new()
	{
		Id = "nyxara", Name = "Nyxara the Maledictus", Aliases = new() { "Nyxara" },
		Look = "young woman knight, long straight silver-lavender hair fading to cyan tips with straight bangs, crimson red eyes, black steel armour covered in green crackle veins, hemispherical black dome pauldrons, thigh-high black armoured high-heeled boots",
		Must = new() { "Nyxara's sword: one broad black greatsword held point down", "the green crackle-vein pattern on all her armour, boots included" },
		Never = new() { "wings on Nyxara", "cape on the shoulders", "crown" },
		Refs = new() { new CharacterRef { File = "1.png", Shows = "Nyxara full body" }, new CharacterRef { File = "8.png", Shows = "Nyxara portrait, face and collar" } },
	};

	static CharacterSheet Yharim() => new()
	{
		Id = "yharim", Name = "Yharim the Fallen", Aliases = new() { "Yharim" },
		Look = "tall muscular man, black armour, tattered dark cape, glowing purple eyes",
		Never = new() { "orange eyes" },
	};

	[Fact]
	public void RemovingArmourKeepsFaceAndHair()
	{
		var n = Nyxara();
		var ch = Directions.Read( "Remove Nyxara's armor", new[] { n } )["nyxara"];
		Assert.True( ch.Outfit );
		Assert.True( ch.OutfitRemovedOnly );
		var c = Directions.Apply( n, ch );
		Assert.Contains( "silver-lavender hair", c.Look );
		Assert.Contains( "crimson red eyes", c.Look );
		Assert.DoesNotContain( "pauldrons", c.Look );
		Assert.DoesNotContain( c.Must, m => m.Contains( "crackle" ) );
		// No weapon asked for: none in the picture.
		Assert.DoesNotContain( c.Must, m => m.Contains( "greatsword" ) );
		Assert.Contains( "naked", c.Never );
		var armed = Directions.Apply( n, Directions.Read( "Remove Nyxara's armor, she holds her sword", new[] { n } )["nyxara"] );
		Assert.Contains( armed.Must, m => m.Contains( "greatsword" ) );
		Assert.True( Directions.Read( "Nyxara standing on a cliff", new[] { n } )["nyxara"].NoWeapon );
		Assert.False( Directions.Read( "Nyxara fighting a dragon", new[] { n } )["nyxara"].NoWeapon );
		Assert.All( c.Refs, r => Assert.Contains( "face", r.Shows ) );
		Assert.Contains( "armour", n.Look ); // the real sheet is untouched
	}

	[Fact]
	public void WhiteDressAndHairUpFollowHerOverTwoSentences()
	{
		var n = Nyxara();
		var ch = Directions.Read( "Nyxara in a garden. Put her in a dress that's white. Put her hair up", new[] { n } )["nyxara"];
		Assert.True( ch.Outfit );
		Assert.False( ch.OutfitRemovedOnly );
		Assert.True( ch.Hair );
		var c = Directions.Apply( n, ch );
		Assert.Contains( "silver-lavender hair", c.Look );
		Assert.DoesNotContain( "long straight", c.Look );
		Assert.DoesNotContain( "naked", c.Never );
	}

	[Fact]
	public void CapeGoesToTheOneWhoGivesIt()
	{
		var cast = new[] { Nyxara(), Yharim() };
		const string text = "Show Yharim removing his cape and giving it over a sleeping Nyxara as a blanket";
		var all = Directions.Read( text, cast );
		Assert.True( all["yharim"].Cape );
		Assert.False( all["nyxara"].Outfit );
		Assert.True( Directions.IsInteraction( text ) );
		Assert.False( Directions.IsInteraction( "Nyxara and Yharim standing" ) );
		var n = Directions.Apply( cast[0], all["nyxara"] );
		Assert.Contains( "armour", n.Look );
	}
}

public class ComposeTests
{
	[Fact]
	public void FlippedFigureLandsOnItsSpot()
	{
		// A 20x40 figure: left half red, right half blue.
		using var fig = new SKBitmap( new SKImageInfo( 20, 40, SKColorType.Rgba8888, SKAlphaType.Premul ) );
		using ( var c = new SKCanvas( fig ) )
		{
			c.Clear( SKColors.Transparent );
			c.DrawRect( 0, 0, 10, 40, new SKPaint { Color = SKColors.Red } );
			c.DrawRect( 10, 0, 10, 40, new SKPaint { Color = SKColors.Blue } );
		}
		using var scene = Pictures.Blank( 200, 100, SKColors.Black );
		const float scale = 2f;
		var feet = new SKPoint( 100, 90 );
		var m = SKMatrix.CreateScale( -scale, scale ).PostConcat( SKMatrix.CreateTranslation( feet.X + 20 * scale / 2, feet.Y - 40 * scale ) );
		var (placed, mask) = WeaponStamp.Place( scene, fig, m );
		using ( placed )
		using ( mask )
		{
			// Flipped: blue now on the left of the feet, red on the right; spans 80..120, 10..90.
			Assert.Equal( SKColors.Blue, placed.GetPixel( 85, 50 ) );
			Assert.Equal( SKColors.Red, placed.GetPixel( 115, 50 ) );
			Assert.Equal( SKColors.Black, placed.GetPixel( 75, 50 ) );
			Assert.Equal( SKColors.Black, placed.GetPixel( 100, 95 ) );
		}
	}
}

public class RewriteTests
{
	[Fact]
	public void RemovingArmourNeverSaysArmour()
	{
		var n = new CharacterSheet { Id = "nyxara", Name = "Nyxara the Maledictus", Aliases = new() { "Nyxara" }, Look = "crimson red eyes, black steel armour" };
		var text = Directions.Rewrite( "Remove Nyxara's armor", new[] { n } );
		Assert.DoesNotContain( "armor", text, StringComparison.OrdinalIgnoreCase );
		Assert.Contains( "sleeveless", text );
		var dress = Directions.Rewrite( "Put Nyxara in a white dress instead of her armour", new[] { n } );
		Assert.Contains( "white dress", dress );
		Assert.DoesNotContain( "armour", dress );
		var c = Directions.Apply( n, Directions.Read( "Remove Nyxara's armor", new[] { n } )["nyxara"] );
		Assert.True( c.RefStrength <= 0.35 );
		Assert.Contains( c.Never, x => x.Contains( "breastplate" ) );
		Assert.Equal( "standing", Directions.Rewrite( "standing", new[] { n } ) );
	}
}

public class LimitsTests
{
	static CharacterSheet Nyx() => new() { Id = "nyxara", Name = "Nyxara the Maledictus", Aliases = new() { "Nyxara" }, Look = "crimson red eyes, black steel armour" };

	[Fact]
	public void NudityBecomesPlainClothesAndIsShown()
	{
		var n = Nyx();
		var text = Directions.Rewrite( "naked", new[] { n } );
		Assert.DoesNotContain( "naked", text, StringComparison.OrdinalIgnoreCase );
		Assert.Contains( "sleeveless", text );
		Assert.True( Directions.Read( "naked", new[] { n } )["nyxara"].OutfitRemovedOnly );
		Assert.Contains( Limits.Notices( "Nyxara nude on a bed", new[] { n } ), x => x.Contains( "No nude" ) );
		var empty = Directions.Rewrite( "a nude meadow", Array.Empty<CharacterSheet>() );
		Assert.DoesNotContain( "nude", empty );
		Assert.Contains( "fully clothed", empty );
		var built = PromptBuilder.Build( "standing", "", new[] { n }, null, false, 0 );
		Assert.Contains( "nude", built.Negative );
	}

	[Fact]
	public void NoticesNameEachLimitHit()
	{
		var n = Nyx();
		Assert.Empty( Limits.Notices( "Nyxara standing in a ruined cathedral", new[] { n } ) );
		Assert.Contains( Limits.Notices( "Remove Nyxara's armor", new[] { n } ), x => x.Contains( "plain clothes" ) );
		Assert.Contains( Limits.Notices( "Nyxara with a sign that says hello", new[] { n } ), x => x.Contains( "No text" ) );
		Assert.Contains( Limits.Notices( "Nyxara holding a golden sword", new[] { n } ), x => x.Contains( "Weapons stay" ) );
		Assert.True( Limits.All.Count >= 7 );
	}
}

public class DesignLockTests
{
	static CharacterSheet Nyx() => new()
	{
		Id = "nyxara", Name = "Nyxara the Maledictus", Aliases = new() { "Nyxara" },
		Look = "long silver-white hair, crimson red eyes, matte black armour with lime-green veins, broad black greatsword with violet runes",
	};

	[Fact]
	public void LooksLockEveryColouredPart()
	{
		var locks = DesignLocks.Effective( Nyx() );
		var eyes = locks.Single( l => l.Part == "eyes" );
		Assert.True( eyes.Auto );
		Assert.Contains( "amber eyes", eyes.Avoid );
		Assert.DoesNotContain( "red eyes", eyes.Avoid );
		var armour = locks.Single( l => l.Part == "armour" );
		Assert.Contains( "purple armor", armour.Avoid );
		Assert.DoesNotContain( "black armor", armour.Avoid );
		Assert.Contains( locks, l => l.Part == "hair" );
		Assert.Contains( "purple", DesignLocks.WeaponOnlyColours( Nyx() ) );
	}

	[Fact]
	public void TypedLockReplacesAutoAndOthersColoursStay()
	{
		var n = Nyx();
		n.Locks.Add( new DesignLock { Part = "eyes", Keep = "vivid crimson eyes with detailed irises" } );
		var eyes = DesignLocks.Effective( n ).Single( l => l.Part == "eyes" );
		Assert.False( eyes.Auto );
		Assert.Contains( "blue eyes", eyes.Avoid );
		Assert.Empty( n.Locks[0].Avoid ); // the sheet itself is not changed
		var blueEyed = new CharacterSheet { Id = "b", Name = "B", Look = "bright blue eyes" };
		var (_, avoid) = DesignLocks.ForPrompt( n, new[] { blueEyed } );
		Assert.DoesNotContain( "blue eyes", avoid );
		Assert.Contains( "amber eyes", avoid );
	}

	[Fact]
	public void NoWeaponMeansNoWeaponColours()
	{
		var n = Nyx();
		var shown = DesignLocks.ForPrompt( n, null, true ).Avoid;
		Assert.Contains( "purple armor", shown );
		Assert.DoesNotContain( "purple glow", shown );
		var ch = Directions.Read( "a close-up portrait of Nyxara", new[] { n } )["nyxara"];
		Assert.True( ch.NoWeapon );
		var copy = Directions.Apply( n, ch );
		Assert.True( copy.WeaponHidden );
		var built = PromptBuilder.Build( "portrait", "", new[] { copy }, null, false, 0 );
		Assert.Contains( "purple glow", built.Negative );
		Assert.DoesNotContain( "greatsword", built.Positive );
		Assert.Contains( "crimson red eyes:1.2", built.Positive );
	}
}

public class LimitSwitchTests
{
	[Fact]
	public void TurnedOffLimitsStopTheirRulesButNudityStays()
	{
		var n = new CharacterSheet { Id = "n", Name = "Nyx", Look = "crimson red eyes, black armour, broad black greatsword with violet runes", Never = new() { "skinny" } };
		try
		{
			Limits.Off = new HashSet<string> { "text", "characters", "weapons", "dragons", "nudity" };
			Assert.True( Limits.IsOn( "nudity" ) );
			Assert.False( Limits.IsOn( "text" ) );
			var built = PromptBuilder.Build( "Nyx holding a sign", "", new[] { n }, null, true, 0 );
			Assert.DoesNotContain( "watermark", built.Negative );
			Assert.DoesNotContain( "amber eyes", built.Negative );
			Assert.DoesNotContain( "purple armor", built.Negative );
			Assert.DoesNotContain( "skinny", built.Negative );
			Assert.Contains( "nude", built.Negative );
			Assert.Empty( Limits.Notices( "Nyx with a sign that says hi", new[] { n } ) );
			Assert.Contains( "TURNED OFF", Limits.Describe() );
		}
		finally
		{
			Limits.Off = Array.Empty<string>();
		}
		var on = PromptBuilder.Build( "Nyx", "", new[] { n }, null, true, 0 );
		Assert.Contains( "watermark", on.Negative );
		Assert.Contains( "amber eyes", on.Negative );
	}
}

public class NudeWordTests
{
	[Fact]
	public void OnlyClearNudityWordsCount()
	{
		var n = new CharacterSheet { Id = "n", Name = "Nyx", Look = "crimson red eyes" };
		foreach ( var fine in new[] { "a strip of light across the sky", "Nyx on bare stone", "stripped bark on a dead tree", "Nyx in black lingerie-style lace sleeves", "Nyx undressed armour stand in the background" } )
			Assert.DoesNotContain( Limits.Notices( fine, new[] { n } ), x => x.Contains( "No nude" ) );
		foreach ( var flagged in new[] { "Nyx naked", "nude Nyx", "Nyx topless", "Nyx with no clothes" } )
			Assert.Contains( Limits.Notices( flagged, new[] { n } ), x => x.Contains( "No nude" ) );
		Assert.Equal( "a strip of light across the sky", Directions.Rewrite( "a strip of light across the sky", new[] { n } ) );
	}
}

public class SheetViewTests
{
	[Fact]
	public void BodyViewsDropTheWeaponAndUseTheirOwnViewPicture()
	{
		var lum = new CharacterSheet
		{
			Id = "l", Name = "Luminous", Look = "long black hair in a high bun with loose strands glowing blue, glowing blue eyes",
			Must = new() { "Luminous's scythe: huge black scythe" },
			Refs = new()
			{
				new CharacterRef { File = "a.png", Shows = "Luminous with her scythe", UseAsReference = true },
				new CharacterRef { File = "b.png", Shows = "Luminous full body, back view, design sheet", UseAsReference = false },
			},
		};
		var back = SheetViews.ForView( lum, "back", out var viewRef );
		Assert.Equal( "b.png", viewRef.File );
		Assert.Single( back.Refs, r => r.UseAsReference );
		Assert.DoesNotContain( back.Must, m => m.Contains( "scythe" ) );
		Assert.True( lum.Refs[0].UseAsReference ); // the real sheet is untouched
		Assert.Same( lum, SheetViews.ForView( lum, "face", out _ ) );
		// The glowing blue strands belong to her hair: blue hair is not kept out.
		var hair = DesignLocks.Effective( lum ).Single( l => l.Part == "hair" );
		Assert.DoesNotContain( "blue hair", hair.Avoid );
		Assert.Contains( "red hair", hair.Avoid );
	}
}

public class StandingPoseTests
{
	[Fact]
	public void EveryViewHasTwoArmsAndTwoLegs()
	{
		foreach ( var facing in new[] { "front", "back", "side" } )
		{
			var f = CsArtMaker.Imaging.Drawings.Standing( 100, 500, 1000, facing );
			foreach ( var j in new[] { "left_hip", "right_hip", "left_knee", "right_knee", "left_ankle", "right_ankle", "left_wrist", "right_wrist" } )
				Assert.True( f.Joints.ContainsKey( j ), $"{facing} misses {j}" );
			Assert.True( f.Joints["left_ankle"][1] > 900 && f.Joints["neck"][1] < 300 ); // whole body in frame
			using var pic = CsArtMaker.Imaging.Drawings.Pose( 600, 1000, new[] { f } );
			Assert.Equal( 600, pic.Width );
			if ( Environment.GetEnvironmentVariable( "CSART_POSE_OUT" ) is { Length: > 0 } dir )
				CsArtMaker.Imaging.Pictures.SavePng( pic, Path.Combine( dir, facing + ".png" ) );
		}
		var back = CsArtMaker.Imaging.Drawings.Standing( 100, 500, 1000, "back" );
		var front = CsArtMaker.Imaging.Drawings.Standing( 100, 500, 1000, "front" );
		Assert.False( back.Joints.ContainsKey( "nose" ) );
		Assert.Equal( front.Joints["right_ankle"][0], back.Joints["left_ankle"][0] );
		Assert.True( SheetViews.IsBody( "side" ) && !SheetViews.IsBody( "face" ) );
	}
}

public class TrainingCaptionTests
{
	[Fact]
	public void CaptionsLeaveTheDesignToTheTriggerWord()
	{
		var root = Path.Combine( Path.GetTempPath(), "csart-train-" + Guid.NewGuid().ToString( "N" ) );
		try
		{
			var home = new CsArtMaker.ArtHome( root );
			var store = new CharacterStore( home );
			var sheet = new CharacterSheet { Id = "nyxara", Name = "Nyxara", Look = "young woman knight, crimson red eyes, matte black armour with lime-green veins", Must = new() { "broad black greatsword with violet lightning" } };
			store.Save( sheet );
			var src = Path.Combine( root, "src.png" );
			using ( var bmp = new SKBitmap( 200, 400 ) ) { bmp.Erase( new SKColor( 20, 20, 20 ) ); CsArtMaker.Imaging.Pictures.SavePng( bmp, src ); }
			store.AddRef( sheet, src, null, "Nyxara full body" );
			store.AddRef( sheet, src, null, "Nyxara portrait, face" );
			store.AddRef( sheet, src, null, "Luminous's scythe blade up close" );
			var work = Path.Combine( root, "set" );
			var config = CsArtMaker.Training.TrainingSet.Export( home, store, sheet, work );
			var captions = Directory.GetFiles( Path.Combine( work, "images" ), "*.txt" ).Select( File.ReadAllText ).ToList();
			Assert.Equal( 4, captions.Count ); // full body x2, portrait x2; the scythe close-up is left out
			Assert.All( captions, c => Assert.StartsWith( "csnyxara woman", c ) );
			Assert.All( captions, c => Assert.DoesNotContain( "crimson", c ) );
			Assert.Contains( captions, c => c.Contains( "holding a sword with purple glow" ) );
			Assert.DoesNotContain( captions.Where( c => c.Contains( "portrait" ) ), c => c.Contains( "sword" ) );
			Assert.StartsWith( "set3|", config.Sources );
		}
		finally
		{
			try { Directory.Delete( root, true ); } catch ( Exception ) { }
		}
	}

	[Fact]
	public void AskingForTheHairstyleSheAlreadyHasChangesNothing()
	{
		var lum = new CharacterSheet { Id = "l", Name = "Luminous", Look = "young woman, long black hair in a high bun with loose strands glowing blue" };
		Assert.False( Directions.Read( "Luminous with black hair tied up in a high bun", new[] { lum } )["l"].Hair );
		Assert.True( Directions.Read( "Luminous with her hair in a ponytail", new[] { lum } )["l"].Hair );
		Assert.True( Directions.Read( "Luminous with her hair loose", new[] { lum } )["l"].Hair );
	}
}
