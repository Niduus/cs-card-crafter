// Copyright (c) 2026 Niduus. All rights reserved.
namespace CsArtMaker.Setup;

/// <summary>One downloadable file the Art Maker can use.</summary>
public sealed record ModelItem(
	string Id,
	string Name,
	string Purpose,
	/// <summary>Path under the models folder, with forward slashes.</summary>
	string File,
	long ApproxBytes,
	bool Required,
	params string[] Urls );

/// <summary>
/// Every model file the Art Maker knows, with where to get it. All are free and download straight from their
/// makers' pages (Hugging Face), with no account. Only the main model is required; the rest unlock tools.
/// </summary>
public static class ModelCatalog
{
	public const string Checkpoint = "dreamshaper8";
	public const string Lcm = "lcm";
	public const string IpAdapter = "ipadapter";
	public const string ClipVision = "clipvision";
	public const string ControlPose = "control-pose";
	public const string ControlScribble = "control-scribble";
	public const string ControlCanny = "control-canny";
	public const string Esrgan = "esrgan";
	public const string ControlTile = "control-tile";
	public const string Cutout = "cutout";
	public const string TextDetect = "text-detect";
	public const string FaceDetect = "face-detect";
	public const string CheckpointXl = "checkpoint-xl";
	public const string VaeXl = "vae-xl";

	/// <summary>Items that come inside an archive: the file to take out of it (the rest is thrown away).</summary>
	public static readonly IReadOnlyDictionary<string, string> ArchiveEntries = new Dictionary<string, string>
	{
		// The detector ships inside RapidOCR's Python package (a zip) on PyPI.
		[TextDetect] = "rapidocr_onnxruntime/models/ch_PP-OCRv4_det_infer.onnx",
	};

	public static readonly IReadOnlyList<ModelItem> All = new[]
	{
		new ModelItem( Checkpoint, "DreamShaper 8", "The main art model (SD 1.5). Needed for everything.",
			"checkpoints/DreamShaper_8_pruned.safetensors", 2_130_000_000, true,
			"https://huggingface.co/Lykon/DreamShaper/resolve/main/DreamShaper_8_pruned.safetensors",
			"https://civitai.com/api/download/models/128713?type=Model&format=SafeTensor&size=pruned&fp=fp16" ),
		new ModelItem( Lcm, "Fast drafts (LCM)", "Makes quick 6-step drafts, about 4x faster.",
			"loras/lcm-lora-sdv1-5.safetensors", 135_000_000, false,
			"https://huggingface.co/latent-consistency/lcm-lora-sdv1-5/resolve/main/pytorch_lora_weights.safetensors" ),
		new ModelItem( IpAdapter, "Look-alike (IP-Adapter Plus)", "Keeps a character looking like their card art.",
			"ipadapter/ip-adapter-plus_sd15.safetensors", 98_000_000, false,
			"https://huggingface.co/h94/IP-Adapter/resolve/main/models/ip-adapter-plus_sd15.safetensors" ),
		new ModelItem( ClipVision, "Image reader (CLIP Vision H)", "Lets the look-alike tool read a reference picture.",
			"clip_vision/clip_vision_h.safetensors", 2_530_000_000, false,
			"https://huggingface.co/h94/IP-Adapter/resolve/main/models/image_encoder/model.safetensors" ),
		new ModelItem( ControlPose, "Pose guide (ControlNet OpenPose)", "Places characters in the poses of a stick-figure guide.",
			"controlnet/control_v11p_sd15_openpose_fp16.safetensors", 723_000_000, false,
			"https://huggingface.co/comfyanonymous/ControlNet-v1-1_fp16_safetensors/resolve/main/control_v11p_sd15_openpose_fp16.safetensors" ),
		new ModelItem( ControlScribble, "Sketch guide (ControlNet Scribble)", "Follows a rough sketch for the layout of a scene.",
			"controlnet/control_v11p_sd15_scribble_fp16.safetensors", 723_000_000, false,
			"https://huggingface.co/comfyanonymous/ControlNet-v1-1_fp16_safetensors/resolve/main/control_v11p_sd15_scribble_fp16.safetensors" ),
		new ModelItem( ControlCanny, "Outline guide (ControlNet Canny)", "Keeps the outlines of an existing picture (redraw in a new style).",
			"controlnet/control_v11p_sd15_canny_fp16.safetensors", 723_000_000, false,
			"https://huggingface.co/comfyanonymous/ControlNet-v1-1_fp16_safetensors/resolve/main/control_v11p_sd15_canny_fp16.safetensors" ),
		new ModelItem( Esrgan, "Sharp enlarger (Real-ESRGAN x4)", "Enlarges finished pictures with crisp edges before the detail pass.",
			"upscalers/RealESRGAN_x4plus.pth", 67_000_000, false,
			"https://github.com/xinntao/Real-ESRGAN/releases/download/v0.1.0/RealESRGAN_x4plus.pth" ),
		new ModelItem( ControlTile, "Detail guide (ControlNet Tile)", "Keeps shapes while the detail pass repaints, so it can add more detail.",
			"controlnet/control_v11f1e_sd15_tile_fp16.safetensors", 723_000_000, false,
			"https://huggingface.co/comfyanonymous/ControlNet-v1-1_fp16_safetensors/resolve/main/control_v11f1e_sd15_tile_fp16.safetensors" ),
		new ModelItem( Cutout, "Background remover (ISNet)", "Cuts characters out of their background for transparent art.",
			"removers/isnet-general-use.onnx", 178_000_000, false,
			"https://github.com/danielgatis/rembg/releases/download/v0.0.0/isnet-general-use.onnx" ),
		new ModelItem( TextDetect, "Text finder (PP-OCRv4)", "Finds invented signatures, logos and letters anywhere in a picture so they are painted out.",
			"removers/ch_PP-OCRv4_det_infer.onnx", 4_700_000, false,
			"https://files.pythonhosted.org/packages/ba/12/1e5497183bdbe782dbb91bad1d0d2297dba4d2831b2652657f7517bfc6df/rapidocr_onnxruntime-1.4.4-py3-none-any.whl" ),
		new ModelItem( CheckpointXl, "DreamShaper XL Turbo (SDXL)", "A stronger art model: smoother, more polished faces and light. Paints at about 1024 px in 8 steps; slower per step than DreamShaper 8. Choose it under Settings > Art model.",
			"checkpoints/DreamShaperXL_Turbo_v2_1.safetensors", 6_939_000_000, false,
			"https://huggingface.co/Lykon/dreamshaper-xl-v2-turbo/resolve/main/DreamShaperXL_Turbo_v2_1.safetensors" ),
		new ModelItem( VaeXl, "SDXL picture decoder (fp16 fix)", "Needed with the SDXL art model: turns its latents into pictures without black or speckled results.",
			"vae/sdxl_vae.safetensors", 334_600_000, false,
			"https://huggingface.co/madebyollin/sdxl-vae-fp16-fix/resolve/main/sdxl_vae.safetensors" ),
		new ModelItem( FaceDetect, "Face finder (RetinaFace)", "Finds the face in each new picture so it is repainted from the character's portrait (their face stays 1:1).",
			"removers/retinaface_mv2.onnx", 12_500_000, false,
			"https://github.com/yakhyo/uniface/releases/download/weights/retinaface_mv2.onnx" ),
	};

	/// <summary>Downloads one item (taking its file out of the archive when it comes in one).</summary>
	public static async Task Download( ArtHome home, ModelItem item, IProgress<DownloadProgress> progress, CancellationToken cancel )
	{
		var target = home.ModelPath( item.File );
		if ( !ArchiveEntries.TryGetValue( item.Id, out var entry ) )
		{
			await Downloader.Download( item.Urls, target, item.Name, progress, cancel );
			return;
		}
		var zip = target + ".zip";
		await Downloader.Download( item.Urls, zip, item.Name, progress, cancel );
		using ( var archive = System.IO.Compression.ZipFile.OpenRead( zip ) )
		{
			var e = archive.GetEntry( entry ) ?? throw new InvalidDataException( $"{item.Name}: {entry} is missing from the download." );
			Directory.CreateDirectory( Path.GetDirectoryName( target )! );
			System.IO.Compression.ZipFileExtensions.ExtractToFile( e, target, true );
		}
		File.Delete( zip );
	}

	public static ModelItem Get( string id ) => All.First( m => m.Id == id );

	public static bool IsInstalled( ArtHome home, string id )
	{
		var item = Get( id );
		var path = home.ModelPath( item.File );
		// A file far smaller than expected is a failed or cut download, not a model.
		return File.Exists( path ) && new FileInfo( path ).Length > item.ApproxBytes / 2;
	}

	public static string PathOf( ArtHome home, string id ) => home.ModelPath( Get( id ).File );

	/// <summary>The guide models by guide kind.</summary>
	public static string ControlFor( GuideKind kind ) => kind switch
	{
		GuideKind.Pose => ControlPose,
		GuideKind.Scribble => ControlScribble,
		GuideKind.Canny => ControlCanny,
		_ => null,
	};
}

public enum GuideKind
{
	None,
	/// <summary>An OpenPose stick figure image (coloured limbs on black).</summary>
	Pose,
	/// <summary>White lines on black: a rough layout sketch.</summary>
	Scribble,
	/// <summary>An existing picture; its outlines are traced and kept.</summary>
	Canny,
}
