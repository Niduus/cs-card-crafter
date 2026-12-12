// Copyright (c) 2026 Niduus. All rights reserved.
using System.Globalization;
using System.Text;
using System.Text.Json;
using CsArtMaker.Setup;

namespace CsArtMaker.Engine;

/// <summary>
/// Writes the engine script (stable-diffusion.cpp DGL) for a job. Only the steps a job uses are written, so an
/// add-on that is not installed is never loaded. Checked against the pinned engine with "sd-cli --check"
/// for every combination (see tests).
/// </summary>
public static class DglWriter
{
	public static string Write( GenerateJob job, ArtHome home )
	{
		job.Normalize();
		if ( job.TileInputs.Count > 0 )
			return WriteTiles( job, home );
		var s = new StringBuilder();
		s.AppendLine( "# version: 0.0.0" );
		s.AppendLine( "# Written by CS Art Maker" );
		s.AppendLine();
		s.AppendLine( "var {" );
		Var( s, "weights", ModelCatalog.PathOf( home, job.Xl ? ModelCatalog.CheckpointXl : ModelCatalog.Checkpoint ) );
		if ( job.Xl )
			Var( s, "vae_path", ModelCatalog.PathOf( home, ModelCatalog.VaeXl ) );
		Var( s, "prompt", job.Prompt );
		Var( s, "negative_prompt", job.NegativePrompt );
		Var( s, "output_path", job.OutputPattern );
		// The engine needs sizes divisible by 64 (latents by 8); encoded pictures aren't aligned by it.
		Var( s, "width", Align( job.Width ) );
		Var( s, "height", Align( job.Height ) );
		Var( s, "steps", job.Steps );
		Var( s, "cfg_scale", job.Cfg );
		Var( s, "method", job.Sampler );
		Var( s, "scheduler", job.Scheduler );
		s.AppendLine( "    seeds = [" + string.Join( ", ", job.Seeds.Select( x => x.ToString( CultureInfo.InvariantCulture ) ) ) + "]" );
		if ( Has( job.InitImage ) )
		{
			Var( s, "init_path", job.InitImage );
			Var( s, "strength", job.Strength );
		}
		if ( Has( job.MaskImage ) )
			Var( s, "mask_path", job.MaskImage );
		if ( job.Guide != GuideKind.None )
		{
			Var( s, "control_path", ModelCatalog.PathOf( home, ModelCatalog.ControlFor( job.Guide ) ) );
			Var( s, "guide_path", job.GuideImage );
			Var( s, "guide_strength", job.GuideStrength );
		}
		if ( job.References.Count > 0 )
		{
			Var( s, "vision_path", ModelCatalog.PathOf( home, ModelCatalog.ClipVision ) );
			Var( s, "ip_adapter_path", ModelCatalog.PathOf( home, ModelCatalog.IpAdapter ) );
			for ( var i = 0; i < job.References.Count; i++ )
			{
				Var( s, $"ref_{i}_path", job.References[i].Image );
				Var( s, $"ref_{i}_strength", job.References[i].Strength );
			}
		}
		var loras = AllLoras( job, home );
		for ( var i = 0; i < loras.Count; i++ )
		{
			Var( s, $"lora_{i}_path", loras[i].Path );
			Var( s, $"lora_{i}_weight", loras[i].Weight );
		}
		s.AppendLine( "}" );
		s.AppendLine();

		// Helpers.
		s.AppendLine( """
			fn fit_canvas(input, width, height) {
			    shape = tensor::shape(input)
			    crop_width = math::min(shape[1], math::floor(shape[2] * width / height))
			    crop_height = math::min(shape[2], math::floor(shape[1] * height / width))
			    start = [math::floor((shape[1] - crop_width) / 2), math::floor((shape[2] - crop_height) / 2)]
			    cropped = tensor::crop(input, axes = [1, 2], start = start, size = [crop_width, crop_height])
			    return tensor::interpolate(cropped, size = [width, height], axes = [1, 2], mode = "bicubic")
			}

			fn slice_sigmas_by_strength(sigmas, strength) {
			    steps = tensor::numel(sigmas) - 1
			    retained = math::min(math::floor(steps * strength) + 1, steps)
			    return sigmas[steps - retained:]
			}
			""" );
		if ( Has( job.MaskImage ) )
			s.AppendLine( """

				fn latent_mask(mask, like) {
				    shape = tensor::shape(like)
				    resized = tensor::interpolate(image::to_f32(mask), size = [shape[0], shape[1]], mode = "nearest")
				    return tensor::broadcast_to(resized, [shape[0], shape[1], 1, shape[3]])
				}
				""" );

		// One image per seed; all models stay loaded across the seeds.
		var masked = Has( job.MaskImage );
		var tiles = job.TiledVae ? ", tiling = tiling()" : "";
		s.AppendLine();
		s.AppendLine( "fn one(seed, guided, base, sigmas, vae" + (masked ? ", denoise_mask" : "") + ", method, output_path) {" );
		s.AppendLine( "    rng = make_rng(\"cuda\", seed = seed)" );
		s.AppendLine( "    start = add_noise(guided, base, tensor::randn_like(base, rng = rng), sigma = sigmas[0])" );
		s.AppendLine( masked
			? "    latent = sample(start, sigmas, predict = guided, method = method, base = base, denoise_mask = denoise_mask, rng = rng)"
			: "    latent = sample(start, sigmas, predict = guided, method = method, rng = rng)" );
		s.AppendLine( $"    image = vae_decode(vae, unet_to_vae_latents(vae, latent){tiles})" );
		s.AppendLine( "    return image::save(output_path, image)" );
		s.AppendLine( "}" );
		s.AppendLine();

		s.AppendLine( "fn main() {" );
		var (unet, text) = LoadModels( s, job, loras );

		s.AppendLine( $"    positive_0 = encode_prompt({text}, prompt, width = width, height = height)" );
		s.AppendLine( $"    negative_0 = encode_prompt({text}, negative_prompt, width = width, height = height)" );
		var pos = "positive_0";
		var neg = "negative_0";

		if ( job.Guide != GuideKind.None )
		{
			s.AppendLine( "    control = controlnet::load(control_path, family = \"sd1\")" );
			s.AppendLine( job.Guide == GuideKind.Canny
				? "    hint = image::to_f32(image::canny(fit_canvas(image::load(guide_path, channels = 3), width, height)), channels = 3)"
				: "    hint = image::to_f32(fit_canvas(image::load(guide_path, channels = 3), width, height), channels = 3)" );
			s.AppendLine( $"    positive_c = controlnet::apply({pos}, control, hint, strength = guide_strength)" );
			s.AppendLine( $"    negative_c = controlnet::apply({neg}, control, hint, strength = guide_strength)" );
			pos = "positive_c";
			neg = "negative_c";
		}

		if ( job.References.Count > 0 )
		{
			s.AppendLine( "    vision = load_vision_encoder(vision_path)" );
			s.AppendLine( "    adapter = ip_adapter::load(ip_adapter_path, family = \"sd1\")" );
			for ( var i = 0; i < job.References.Count; i++ )
			{
				// IP-Adapter Plus: unpooled features, and a zeroed input for the negative side.
				s.AppendLine( $"    reference_{i} = image::load(ref_{i}_path, channels = 3)" );
				s.AppendLine( $"    ref_pos_{i} = ip_adapter::project(adapter, encode_vision(vision, reference_{i}))" );
				s.AppendLine( $"    ref_neg_{i} = ip_adapter::project(adapter, encode_vision(vision, reference_{i}, zero_input = true))" );
				s.AppendLine( $"    positive_r{i} = ip_adapter::apply({pos}, adapter, ref_pos_{i}, strength = ref_{i}_strength)" );
				s.AppendLine( $"    negative_r{i} = ip_adapter::apply({neg}, adapter, ref_neg_{i}, strength = ref_{i}_strength)" );
				pos = $"positive_r{i}";
				neg = $"negative_r{i}";
			}
		}

		s.AppendLine( $"    pos = predictor({unet}, {pos}, prediction = \"eps\")" );
		s.AppendLine( $"    neg = predictor({unet}, {neg}, prediction = \"eps\")" );
		s.AppendLine( "    guided = cfg(pos, neg, scale = cfg_scale)" );

		if ( Has( job.InitImage ) )
		{
			s.AppendLine( "    source = fit_canvas(image::load(init_path, channels = 3), width, height)" );
			s.AppendLine( "    encode_rng = make_rng(\"cuda\", seed = seeds[0])" );
			s.AppendLine( $"    base = vae_to_unet_latents(vae, vae_encode(vae, image::to_f32(source, channels = 3), rng = encode_rng{tiles}))" );
			s.AppendLine( "    sigmas = slice_sigmas_by_strength(make_sigmas(guided, latent = base, scheduler = scheduler, steps = steps), strength)" );
		}
		else
		{
			s.AppendLine( "    base = tensor::zeros(latent_shape(vae, width = width, height = height))" );
			s.AppendLine( "    sigmas = make_sigmas(guided, latent = base, scheduler = scheduler, steps = steps)" );
		}

		if ( masked )
		{
			s.AppendLine( "    gray = tensor::grayscale(image::load(mask_path, channels = 3), axis = 0)" );
			s.AppendLine( "    binary_mask = tensor::threshold(gray, threshold = 128, low = 0, high = 255)" );
			s.AppendLine( "    region = tensor::interpolate(binary_mask, size = [width, height], axes = [1, 2], mode = \"nearest_exact\")" );
			s.AppendLine( "    denoise_mask = tensor::max_pool2d(latent_mask(region, like = base), kernel = [3, 3], padding_before = [1, 1])" );
			s.AppendLine( "    paths = map(seeds, process = one, guided = guided, base = base, sigmas = sigmas, vae = vae, denoise_mask = denoise_mask, method = method, output_path = output_path)" );
		}
		else
		{
			s.AppendLine( "    paths = map(seeds, process = one, guided = guided, base = base, sigmas = sigmas, vae = vae, method = method, output_path = output_path)" );
		}
		s.AppendLine( "    return {output_path = paths}" );
		s.AppendLine( "}" );
		return s.ToString();
	}

	/// <summary>Loads the painting model, text reader and VAE, and applies the LoRAs. Returns the names to use.</summary>
	static (string Unet, string Text) LoadModels( StringBuilder s, GenerateJob job, List<LoraUse> loras )
	{
		var attention = job.Attention is "flash" or "off" ? $", attn_type = \"{job.Attention}\"" : "";
		var family = job.Xl ? "sdxl" : "sd1";
		s.AppendLine( $"    base_unet = load_unet(weights, family = \"{family}\"{attention})" );
		s.AppendLine( $"    base_text = load_text_encoder(weights, family = \"{family}\")" );
		// SDXL uses the fp16-fixed decoder (the checkpoint's own one turns black in half precision).
		s.AppendLine( job.Xl ? "    vae = load_vae(vae_path, family = \"sdxl\", conv_scale = 0.03125)" : "    vae = load_vae(weights, family = \"sd1\")" );
		var unet = "base_unet";
		var text = "base_text";
		for ( var i = 0; i < loras.Count; i++ )
		{
			s.AppendLine( $"    lora_{i} = load_lora(lora_{i}_path)" );
			s.AppendLine( $"    unet_{i} = apply_lora({unet}, lora_{i}, weight = lora_{i}_weight)" );
			unet = $"unet_{i}";
			// Only LoRAs with text-reader weights touch the text reader (the LCM one has none).
			if ( !loras[i].UnetOnly && LoraInfo.HasTextEncoder( loras[i].Path ) )
			{
				s.AppendLine( $"    text_{i} = apply_lora({text}, lora_{i}, weight = lora_{i}_weight)" );
				text = $"text_{i}";
			}
		}
		return (unet, text);
	}

	/// <summary>
	/// A detail pass: every tile (same size) is encoded, lightly re-noised to Strength, repainted and saved in
	/// order (000.png, 001.png...). With TileGuide each tile also guides itself (ControlNet Tile).
	/// </summary>
	static string WriteTiles( GenerateJob job, ArtHome home )
	{
		var s = new StringBuilder();
		s.AppendLine( "# version: 0.0.0" );
		s.AppendLine( "# Written by CS Art Maker (detail pass)" );
		s.AppendLine();
		s.AppendLine( "var {" );
		Var( s, "weights", ModelCatalog.PathOf( home, job.Xl ? ModelCatalog.CheckpointXl : ModelCatalog.Checkpoint ) );
		if ( job.Xl )
			Var( s, "vae_path", ModelCatalog.PathOf( home, ModelCatalog.VaeXl ) );
		Var( s, "prompt", job.Prompt );
		Var( s, "negative_prompt", job.NegativePrompt );
		Var( s, "output_path", job.OutputPattern );
		// The engine needs sizes divisible by 64 (latents by 8); encoded pictures aren't aligned by it.
		Var( s, "width", Align( job.Width ) );
		Var( s, "height", Align( job.Height ) );
		Var( s, "steps", job.Steps );
		Var( s, "cfg_scale", job.Cfg );
		Var( s, "method", job.Sampler );
		Var( s, "scheduler", job.Scheduler );
		Var( s, "strength", job.Strength );
		Var( s, "seed", (int)(job.Seeds[0] % int.MaxValue) );
		s.AppendLine( "    tiles = [" + string.Join( ", ", job.TileInputs.Select( t => JsonSerializer.Serialize( t ) ) ) + "]" );
		if ( job.TileGuide )
		{
			Var( s, "control_path", ModelCatalog.PathOf( home, ModelCatalog.ControlTile ) );
			Var( s, "guide_strength", job.TileGuideStrength );
		}
		var loras = AllLoras( job, home );
		for ( var i = 0; i < loras.Count; i++ )
		{
			Var( s, $"lora_{i}_path", loras[i].Path );
			Var( s, $"lora_{i}_weight", loras[i].Weight );
		}
		s.AppendLine( "}" );
		s.AppendLine();
		s.AppendLine( """
			fn slice_sigmas_by_strength(sigmas, strength) {
			    steps = tensor::numel(sigmas) - 1
			    retained = math::min(math::floor(steps * strength) + 1, steps)
			    return sigmas[steps - retained:]
			}
			""" );
		s.AppendLine();
		var guided = job.TileGuide;
		s.AppendLine( guided
			? "fn tile_one(tile_path, unet, positive, negative, control, guide_strength, cfg_scale, vae, method, scheduler, steps, strength, seed, output_path) {"
			: "fn tile_one(tile_path, guided, vae, method, scheduler, steps, strength, seed, output_path) {" );
		s.AppendLine( "    source = image::to_f32(image::load(tile_path, channels = 3), channels = 3)" );
		if ( guided )
		{
			s.AppendLine( "    positive_c = controlnet::apply(positive, control, source, strength = guide_strength)" );
			s.AppendLine( "    negative_c = controlnet::apply(negative, control, source, strength = guide_strength)" );
			s.AppendLine( "    guided = cfg(predictor(unet, positive_c, prediction = \"eps\"), predictor(unet, negative_c, prediction = \"eps\"), scale = cfg_scale)" );
		}
		s.AppendLine( "    rng = make_rng(\"cuda\", seed = seed)" );
		s.AppendLine( "    base = vae_to_unet_latents(vae, vae_encode(vae, source, rng = rng))" );
		s.AppendLine( "    sigmas = slice_sigmas_by_strength(make_sigmas(guided, latent = base, scheduler = scheduler, steps = steps), strength)" );
		s.AppendLine( "    start = add_noise(guided, base, tensor::randn_like(base, rng = rng), sigma = sigmas[0])" );
		s.AppendLine( "    latent = sample(start, sigmas, predict = guided, method = method, rng = rng)" );
		s.AppendLine( "    image = vae_decode(vae, unet_to_vae_latents(vae, latent))" );
		s.AppendLine( "    return image::save(output_path, image)" );
		s.AppendLine( "}" );
		s.AppendLine();
		s.AppendLine( "fn main() {" );
		var (unet, text) = LoadModels( s, job, loras );
		s.AppendLine( $"    positive = encode_prompt({text}, prompt, width = width, height = height)" );
		s.AppendLine( $"    negative = encode_prompt({text}, negative_prompt, width = width, height = height)" );
		if ( guided )
		{
			s.AppendLine( "    control = controlnet::load(control_path, family = \"sd1\")" );
			s.AppendLine( $"    paths = map(tiles, process = tile_one, unet = {unet}, positive = positive, negative = negative, control = control, guide_strength = guide_strength, cfg_scale = cfg_scale, vae = vae, method = method, scheduler = scheduler, steps = steps, strength = strength, seed = seed, output_path = output_path)" );
		}
		else
		{
			s.AppendLine( $"    guided = cfg(predictor({unet}, positive, prediction = \"eps\"), predictor({unet}, negative, prediction = \"eps\"), scale = cfg_scale)" );
			s.AppendLine( "    paths = map(tiles, process = tile_one, guided = guided, vae = vae, method = method, scheduler = scheduler, steps = steps, strength = strength, seed = seed, output_path = output_path)" );
		}
		s.AppendLine( "    return {output_path = paths}" );
		s.AppendLine( "}" );
		return s.ToString();
	}

	/// <summary>Nearest multiple of 64 (at least 64), the way the engine aligns its own latents.</summary>
	public static int Align( int size ) => Math.Max( 64, (int)Math.Round( size / 64.0, MidpointRounding.AwayFromZero ) * 64 );

	/// <summary>Enlarges one picture with the ESRGAN upscaler (4x), saved as 000.png.</summary>
	public static string WriteUpscale( string input, string outputPattern, ArtHome home )
	{
		var s = new StringBuilder();
		s.AppendLine( "# version: 0.0.0" );
		s.AppendLine( "# Written by CS Art Maker (enlarge)" );
		s.AppendLine();
		s.AppendLine( "var {" );
		Var( s, "input_path", input );
		Var( s, "upscaler_path", ModelCatalog.PathOf( home, ModelCatalog.Esrgan ) );
		Var( s, "output_path", outputPattern );
		s.AppendLine( "}" );
		s.AppendLine();
		s.AppendLine( "fn main() {" );
		s.AppendLine( "    upscaler = load_upscaler(upscaler_path)" );
		s.AppendLine( "    enlarged = upscale(upscaler, image::load(input_path, channels = 3))" );
		s.AppendLine( "    return {output_path = image::save(output_path, enlarged)}" );
		s.AppendLine( "}" );
		return s.ToString();
	}

	/// <summary>The draft mode's LCM add-on joins the job's own LoRAs.</summary>
	static List<LoraUse> AllLoras( GenerateJob job, ArtHome home )
	{
		var all = new List<LoraUse>( job.Loras );
		if ( job.Draft )
			all.Insert( 0, new LoraUse( ModelCatalog.PathOf( home, ModelCatalog.Lcm ), 1.0, UnetOnly: true ) );
		return all;
	}

	/// <summary>The add-on models a job needs that are not installed yet (empty = ready to run).</summary>
	public static List<ModelItem> Missing( GenerateJob job, ArtHome home )
	{
		var ids = job.Xl ? new List<string> { ModelCatalog.CheckpointXl, ModelCatalog.VaeXl } : new List<string> { ModelCatalog.Checkpoint };
		if ( job.Draft )
			ids.Add( ModelCatalog.Lcm );
		if ( job.References.Count > 0 )
		{
			ids.Add( ModelCatalog.IpAdapter );
			ids.Add( ModelCatalog.ClipVision );
		}
		if ( job.Guide != GuideKind.None )
			ids.Add( ModelCatalog.ControlFor( job.Guide ) );
		if ( job.TileInputs.Count > 0 && job.TileGuide )
			ids.Add( ModelCatalog.ControlTile );
		return ids.Where( id => !ModelCatalog.IsInstalled( home, id ) ).Select( ModelCatalog.Get ).ToList();
	}

	static bool Has( string value ) => !string.IsNullOrWhiteSpace( value );

	static void Var( StringBuilder s, string name, string value ) =>
		s.AppendLine( $"    {name} = {JsonSerializer.Serialize( value ?? "" )}" );

	static void Var( StringBuilder s, string name, int value ) =>
		s.AppendLine( $"    {name} = {value.ToString( CultureInfo.InvariantCulture )}" );

	/// <summary>Numbers always carry a decimal point: DGL keeps ints and floats apart.</summary>
	static void Var( StringBuilder s, string name, double value ) =>
		s.AppendLine( $"    {name} = {value.ToString( "0.0###", CultureInfo.InvariantCulture )}" );
}
