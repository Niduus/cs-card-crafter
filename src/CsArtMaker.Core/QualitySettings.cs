// Copyright (c) 2026 Niduus. All rights reserved.
using CsArtMaker.Imaging;

namespace CsArtMaker;

/// <summary>
/// How pictures are painted and finished. A picture is first painted at about BaseSize px (SD 1.5's comfort
/// zone), then finished: enlarged by Scale (with the ESRGAN upscaler when installed) and repainted tile by tile
/// at low strength, DetailPasses times, which adds real detail (armour engraving, hair strands, sword runes)
/// instead of just stretching pixels. Tiles keep every run inside the graphics card's memory.
/// </summary>
public sealed class QualitySettings
{
	public const string Fast = "Fast";
	public const string Standard = "Standard";
	public const string HighDetail = "High detail";
	public const string Maximum = "Maximum";
	public const string Custom = "Custom";
	public static readonly string[] Presets = { Fast, Standard, HighDetail, Maximum, Custom };

	public string Name { get; set; } = HighDetail;

	// First picture
	/// <summary>Long side of the first picture, in px. 640-832 suits SD 1.5; higher can repeat subjects.</summary>
	public int BaseSize { get; set; } = 768;
	public int Steps { get; set; } = 32;
	public double Cfg { get; set; } = 7.0;
	public string Sampler { get; set; } = "dpm++2m";
	public string Scheduler { get; set; } = "karras";

	// Finishing
	/// <summary>Finish every new picture right away (otherwise use Finish on the ones you like).</summary>
	public bool FinishNew { get; set; } = true;
	/// <summary>Final size as a multiple of the first picture (2.0: 768 -> 1536 px). Set from FinalSize when that is given.</summary>
	public double Scale { get; set; } = 2.0;
	/// <summary>Final long side in px (1536 = Nyxara's card art). 0 = use Scale.</summary>
	public int FinalSize { get; set; } = 1536;
	/// <summary>Final sizes offered in the app (long side, px).</summary>
	public static readonly int[] FinalSizes = { 1024, 1280, 1536, 1792, 2048, 2304 };
	/// <summary>"esrgan" (sharp AI enlarging, needs its download) or "smooth" (plain resize).</summary>
	public string Upscaler { get; set; } = "esrgan";
	/// <summary>How many times the enlarged picture is repainted for detail (0 = only enlarge).</summary>
	public int DetailPasses { get; set; } = 1;
	/// <summary>How much each detail pass may change: 0.25 keeps it very close, 0.5 reinvents small details.</summary>
	public double DetailStrength { get; set; } = 0.35;
	/// <summary>Steps for a full repaint; a detail pass runs Steps x Strength of them.</summary>
	public int DetailSteps { get; set; } = 40;
	/// <summary>640 keeps an 8 GB card out of shared memory (768 tiles ran 6x slower on an RX 580 and froze the PC).</summary>
	public int TileSize { get; set; } = 640;
	public int TileOverlap { get; set; } = 96;
	/// <summary>Use the tile guide (ControlNet Tile) when installed: keeps shapes, allows stronger detail.</summary>
	public bool TileGuide { get; set; } = true;
	public double TileGuideStrength { get; set; } = 0.6;

	/// <summary>"Pop" (0 off .. 1 strong): lighting/glow/texture/particle words in the prompt plus a finishing grade
	/// (clarity, bloom, vibrance) on finished pictures. Style only; never changes a character's design.</summary>
	public double Pop { get; set; } = 0.5;

	/// <summary>Repaint the bottom corners of each new picture with plain background (removes invented signatures).</summary>
	public bool CleanCorners { get; set; } = true;

	/// <summary>"sd15" (DreamShaper 8), "xl" (DreamShaper XL Turbo, when downloaded) or "nano" (Nano Banana Pro,
	/// Google's online image model, with the user's own API key).</summary>
	public string ArtModel { get; set; } = "sd15";
	/// <summary>Google model id used when ArtModel is "nano".</summary>
	public string NanoModel { get; set; } = "gemini-nano-banana-3";
	/// <summary>Picture size asked of Google: 1K, 2K or 4K (long side about 1024, 2048 or 4096 px).</summary>
	public string NanoSize { get; set; } = "2K";
	/// <summary>House rules sent with every Google request (system instruction + final check). Empty = NanoRules.Default.</summary>
	public string NanoRules { get; set; } = "";
	/// <summary>Compare each Google picture with the character's references and paint again when it drifts.</summary>
	public bool NanoCheck { get; set; } = true;
	/// <summary>Google model that does the comparing (a cheap text+vision model, not an image model).</summary>
	public string NanoCheckModel { get; set; } = "gemini-flash-latest";
	/// <summary>Likeness score (0-100) a picture needs to pass the check.</summary>
	public int NanoPassScore { get; set; } = 80;
	/// <summary>Extra paints allowed per picture when it drifts (each one is billed). 0 = never repaint.</summary>
	public int NanoRetries { get; set; } = 2;
	/// <summary>Stop painting online once this month's estimated spend reaches this many US dollars. 0 = no cap.</summary>
	public double NanoMonthlyCap { get; set; } = 5.0;
	/// <summary>Your price per picture in US dollars (from Google's pricing page). 0 = the app's built-in estimate.</summary>
	public double NanoPicturePrice { get; set; } = 0;

	/// <summary>Find the face in each new picture of one character and repaint it from their portrait reference.</summary>
	public bool FaceFix { get; set; } = true;

	// Engine
	/// <summary>"auto", "flash" (less memory) or "off".</summary>
	public string Attention { get; set; } = "auto";
	/// <summary>Decode big pictures in pieces (needed above about 1 megapixel on 8 GB cards).</summary>
	public bool TiledVae { get; set; } = true;

	public static QualitySettings Preset( string name ) => name switch
	{
		Fast => new QualitySettings { Name = Fast, BaseSize = 704, Steps = 24, FinishNew = false, FinalSize = 1024, DetailPasses = 1, DetailStrength = 0.3 },
		Standard => new QualitySettings { Name = Standard, BaseSize = 704, Steps = 28, FinishNew = true, FinalSize = 1024, DetailPasses = 1, DetailStrength = 0.3 },
		Maximum => new QualitySettings { Name = Maximum, BaseSize = 768, Steps = 40, FinishNew = true, FinalSize = 2048, DetailPasses = 2, DetailStrength = 0.4, DetailSteps = 44 },
		_ => new QualitySettings(),
	};

	public QualitySettings Copy() => (QualitySettings)MemberwiseClone();

	/// <summary>Keeps every value in a range the engine and an 8 GB card can handle.</summary>
	public QualitySettings Clamped()
	{
		var q = Copy();
		q.BaseSize = Math.Clamp( q.BaseSize / 8 * 8, 512, 1024 );
		q.Steps = Math.Clamp( q.Steps, 8, 100 );
		q.Cfg = Math.Clamp( q.Cfg, 1.0, 15.0 );
		if ( q.FinalSize > 0 )
		{
			q.FinalSize = Math.Clamp( q.FinalSize / 8 * 8, q.BaseSize, 3072 );
			q.Scale = (double)q.FinalSize / q.BaseSize;
		}
		q.Scale = Math.Clamp( q.Scale, 1.0, 4.0 );
		q.DetailPasses = Math.Clamp( q.DetailPasses, 0, 3 );
		q.DetailStrength = Math.Clamp( q.DetailStrength, 0.1, 0.7 );
		q.DetailSteps = Math.Clamp( q.DetailSteps, 10, 100 );
		q.TileSize = Math.Clamp( q.TileSize / 64 * 64, 384, 1024 );
		q.TileOverlap = Math.Clamp( q.TileOverlap / 8 * 8, 32, q.TileSize / 3 / 8 * 8 );
		q.TileGuideStrength = Math.Clamp( q.TileGuideStrength, 0.2, 1.0 );
		q.Pop = Math.Clamp( q.Pop, 0, 1 );
		q.NanoRetries = Math.Clamp( q.NanoRetries, 0, 5 );
		q.NanoPassScore = Math.Clamp( q.NanoPassScore, 0, 100 );
		q.NanoMonthlyCap = Math.Max( 0, q.NanoMonthlyCap );
		q.NanoPicturePrice = Math.Max( 0, q.NanoPicturePrice );
		if ( string.IsNullOrWhiteSpace( q.NanoCheckModel ) ) q.NanoCheckModel = "gemini-flash-latest";
		if ( string.IsNullOrWhiteSpace( q.Sampler ) ) q.Sampler = "dpm++2m";
		if ( string.IsNullOrWhiteSpace( q.Scheduler ) ) q.Scheduler = "karras";
		if ( q.Attention is not ("auto" or "flash" or "off") ) q.Attention = "auto";
		if ( q.Upscaler is not ("esrgan" or "smooth") ) q.Upscaler = "esrgan";
		return q;
	}

	/// <summary>The first picture's size for a shape, from BaseSize (long side).</summary>
	public (int Width, int Height) SizeFor( string shape )
	{
		var b = Clamped().BaseSize;
		static int R( double v ) => (int)Math.Round( v / 8 ) * 8;
		return (shape ?? "card").ToLowerInvariant() switch
		{
			"square" => (R( b * 0.8 ), R( b * 0.8 )),
			"portrait" => (R( b / 1.375 ), b),
			"wide" => (b, R( b * 0.5625 )),
			_ => (b, R( b / Pictures.CardArtAspect )),
		};
	}

	/// <summary>Rough seconds for one finished picture, from the last measured speed (seconds per ~0.36 MP picture).</summary>
	public double EstimateSeconds( double secondsPerBase, string shape = "card" )
	{
		if ( secondsPerBase <= 0 )
			secondsPerBase = 65;
		var q = Clamped();
		var (w, h) = SizeFor( shape );
		var perPixelStep = secondsPerBase / (704.0 * 488 * 28);
		var total = perPixelStep * w * h * q.Steps;
		if ( q.FinishNew )
		{
			var fw = w * q.Scale;
			var fh = h * q.Scale;
			var tiles = Tiles.Count( (int)fw, q.TileSize, q.TileOverlap ) * Tiles.Count( (int)fh, q.TileSize, q.TileOverlap );
			var tileSide = Math.Min( q.TileSize, Math.Max( fw, fh ) );
			for ( var pass = 0; pass < q.DetailPasses; pass++ )
				total += tiles * perPixelStep * tileSide * tileSide * Math.Max( 1, q.DetailSteps * q.DetailStrength ) * (q.TileGuide ? 1.3 : 1.0);
			if ( q.Upscaler == "esrgan" )
				total += 30;
		}
		return total;
	}
}
