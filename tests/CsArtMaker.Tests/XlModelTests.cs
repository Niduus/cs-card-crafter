// Copyright (c) 2026 Niduus. All rights reserved.
using CsArtMaker.Engine;
using CsArtMaker.Setup;
using Xunit;

namespace CsArtMaker.Tests;

public class XlModelTests
{
	[Fact]
	public void XlJobsDropSd15AddOnsAndPaintNearOneMegapixel()
	{
		var job = new GenerateJob { Prompt = "a knight", Width = 768, Height = 528, Steps = 32, Cfg = 7, Draft = true };
		job.References.Add( new Reference( "r.png", 0.5 ) );
		job.Loras.Add( new LoraUse( "nyxara.safetensors", 0.8 ) );
		job.Guide = GuideKind.Pose;
		job.GuideImage = "g.png";
		XlModel.Apply( job );
		Assert.True( job.Xl );
		Assert.Empty( job.References );
		Assert.Empty( job.Loras );
		Assert.Equal( GuideKind.None, job.Guide );
		Assert.False( job.Draft );
		Assert.Equal( 2.0, job.Cfg );
		Assert.InRange( job.Width * job.Height, 900_000, 1_200_000 );
		Assert.Equal( 0, job.Width % 64 );
	}

	/// <summary>Writes plain, masked and tile SDXL scripts to CS_XL_SCRIPTS (a folder) for "sd-cli --check".</summary>
	[Fact]
	public void WritesXlScripts()
	{
		var folder = Environment.GetEnvironmentVariable( "CS_XL_SCRIPTS" );
		using var t = new TempHome();
		var plain = new GenerateJob { Prompt = "a knight", NegativePrompt = "blurry", Width = 768, Height = 528 };
		XlModel.Apply( plain );
		var masked = new GenerateJob { Prompt = "a face", Width = 640, Height = 640, InitImage = "a.png", MaskImage = "m.png", Strength = 0.3 };
		XlModel.Apply( masked );
		var tiles = new GenerateJob { Prompt = "detail", Width = 640, Height = 640, Strength = 0.35 };
		tiles.TileInputs.Add( "t0.png" );
		XlModel.Apply( tiles );
		var scripts = new[] { ("plain", DglWriter.Write( plain, t.Home )), ("masked", DglWriter.Write( masked, t.Home )), ("tiles", DglWriter.Write( tiles, t.Home )) };
		foreach ( var (name, script) in scripts )
		{
			Assert.Contains( "family = \"sdxl\"", script );
			Assert.Contains( "sdxl_vae.safetensors", script );
			Assert.Contains( "DreamShaperXL_Turbo_v2_1", script );
			if ( !string.IsNullOrEmpty( folder ) )
				File.WriteAllText( Path.Combine( folder, name + ".dgl" ), script );
		}
	}
}
