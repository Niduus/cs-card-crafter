// Copyright (c) 2026 Niduus. All rights reserved.
using CsArtMaker.Setup;

namespace CsArtMaker.Engine;

/// <summary>A look-alike reference: a picture whose character (colours, outfit, face) the result should copy.</summary>
public sealed record Reference( string Image, double Strength = 0.7 );

/// <summary>An add-on style model (a trained character LoRA, for example) and how strongly to use it.</summary>
public sealed record LoraUse( string Path, double Weight = 1.0, bool UnetOnly = false );

/// <summary>
/// One run of the engine. Every option maps straight onto a step of the engine script:
/// a start picture (img2img), a mask (repaint only that area), a guide (pose, sketch or outlines),
/// look-alike references (IP-Adapter), add-on LoRAs and the fast draft mode.
/// </summary>
public sealed class GenerateJob
{
	public string Prompt { get; set; } = "";
	public string NegativePrompt { get; set; } = "";
	public int Width { get; set; } = 704;
	public int Height { get; set; } = 480;
	public int Steps { get; set; } = 28;
	public double Cfg { get; set; } = 7.0;
	public string Sampler { get; set; } = "dpm++2m";
	public string Scheduler { get; set; } = "karras";
	public List<long> Seeds { get; set; } = new() { 1 };

	/// <summary>Fast draft: the LCM add-on with 6 steps (about 4x quicker, rougher).</summary>
	public bool Draft { get; set; }
	/// <summary>Painted with the SDXL art model (set by <see cref="XlModel.Adapt"/>).</summary>
	public bool Xl { get; set; }

	/// <summary>Start from this picture instead of noise. Strength 0 keeps it, 1 ignores it.</summary>
	public string InitImage { get; set; }
	public double Strength { get; set; } = 0.6;

	/// <summary>White = repaint, black = keep. Needs InitImage.</summary>
	public string MaskImage { get; set; }

	public GuideKind Guide { get; set; } = GuideKind.None;
	public string GuideImage { get; set; }
	public double GuideStrength { get; set; } = 0.9;

	public List<Reference> References { get; set; } = new();
	public List<LoraUse> Loras { get; set; } = new();

	/// <summary>Decode in tiles: needed for big finishing passes on an 8 GB card.</summary>
	public bool TiledVae { get; set; }

	/// <summary>Output file pattern with one %03d, e.g. ".../jobs/abc/%03d.png" (written 000, 001... in seed order).</summary>
	public string OutputPattern { get; set; } = "";

	/// <summary>Detail pass: repaint each of these same-size tiles at Strength (instead of one picture per seed).</summary>
	public List<string> TileInputs { get; set; } = new();
	/// <summary>With TileInputs: guide each tile by itself (ControlNet Tile) so shapes hold at higher strength.</summary>
	public bool TileGuide { get; set; }
	public double TileGuideStrength { get; set; } = 0.6;

	/// <summary>Attention kernel for the painting model: "auto", "flash" (less memory) or "off".</summary>
	public string Attention { get; set; } = "auto";

	/// <summary>How many pictures the run saves.</summary>
	public int ImageCount => TileInputs.Count > 0 ? TileInputs.Count : Seeds.Count;

	/// <summary>Brings the job into a shape the engine accepts (sizes on the 8 pixel grid, draft settings).</summary>
	public void Normalize()
	{
		Width = Math.Clamp( Width / 8 * 8, 256, 2048 );
		Height = Math.Clamp( Height / 8 * 8, 256, 2048 );
		Strength = Math.Clamp( Strength, 0.05, 1.0 );
		if ( Seeds.Count == 0 )
			Seeds.Add( Random.Shared.NextInt64( 1, int.MaxValue ) );
		if ( Draft )
		{
			Steps = Math.Clamp( Steps, 4, 8 );
			Cfg = Math.Clamp( Cfg, 1.0, 2.0 );
			Sampler = "lcm";
			Scheduler = "lcm";
		}
		if ( string.IsNullOrEmpty( MaskImage ) == false && string.IsNullOrEmpty( InitImage ) )
			throw new ArgumentException( "A mask needs a start picture to repaint." );
		if ( TileInputs.Count > 0 && (Guide != GuideKind.None || References.Count > 0 || !string.IsNullOrEmpty( MaskImage )) )
			throw new ArgumentException( "A detail pass takes no guide, references or mask." );
		if ( Guide != GuideKind.None && string.IsNullOrEmpty( GuideImage ) )
			throw new ArgumentException( "A guide needs a guide picture." );
	}
}
