// Copyright (c) 2026 Niduus. All rights reserved.
using CsArtMaker.Setup;

namespace CsArtMaker.Engine;

/// <summary>
/// The SDXL art model (DreamShaper XL Turbo). When it is chosen in Settings and downloaded, every job is painted
/// with it: about 1024 px, 8 steps, CFG 2. The SD 1.5 add-ons don't fit SDXL, so look-alike references, guides and
/// LoRAs (character LoRAs and the fast-draft one) are left out; character looks come from the sheet words, and
/// faces from the card-art face stamp.
/// </summary>
public static class XlModel
{
	/// <summary>True when Settings choose SDXL and both of its files are downloaded.</summary>
	public static bool Active( ArtHome home ) =>
		(ArtSettings.Load( home ).Quality?.ArtModel ?? "sd15") == "xl"
		&& ModelCatalog.IsInstalled( home, ModelCatalog.CheckpointXl ) && ModelCatalog.IsInstalled( home, ModelCatalog.VaeXl );

	public static void Adapt( GenerateJob job, ArtHome home )
	{
		if ( !Active( home ) )
			return;
		Apply( job );
	}

	/// <summary>Turns a job into an SDXL Turbo job (separate from settings so tests can call it).</summary>
	public static void Apply( GenerateJob job )
	{
		job.Xl = true;
		job.References.Clear();
		job.Guide = GuideKind.None;
		job.GuideImage = null;
		job.Loras.Clear();
		job.TileGuide = false;
		job.Steps = job.Draft ? 5 : 8;
		job.Draft = false;
		job.Cfg = 2.0;
		job.Sampler = "dpm++2m";
		job.Scheduler = "karras";
		if ( job.TileInputs.Count > 0 )
			return;
		// SDXL's comfort zone is about one megapixel: small areas (a fix) are painted bigger and scaled back after.
		var area = (double)job.Width * job.Height;
		var scale = Math.Sqrt( 1024.0 * 1024 / area );
		scale = area < 1024.0 * 1024 ? Math.Min( scale, 2.0 ) : Math.Max( scale, 0.75 );
		job.Width = (int)Math.Round( job.Width * scale / 64 ) * 64;
		job.Height = (int)Math.Round( job.Height * scale / 64 ) * 64;
		job.TiledVae = true;
	}
}
