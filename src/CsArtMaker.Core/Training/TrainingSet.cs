// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.Json;
using CsArtMaker.Characters;
using CsArtMaker.Imaging;
using CsArtMaker.Setup;
using SkiaSharp;

namespace CsArtMaker.Training;

/// <summary>What the training notebook needs to know about a training set (config.json in the zip).</summary>
public sealed class TrainingConfig
{
	public string Character { get; set; } = "";
	/// <summary>The made-up word the LoRA learns to mean this character, e.g. "csnyxara".</summary>
	public string Trigger { get; set; } = "";
	/// <summary>What kind of thing they are (woman, man, dragon, creature), so the rest of the model stays intact.</summary>
	public string Class { get; set; } = "";
	public int Pictures { get; set; }
	/// <summary>Training steps the notebook runs (about 100 per picture, 1200-2400).</summary>
	public int Steps { get; set; }
	public int Resolution { get; set; } = 512;
	public int Rank { get; set; } = 16;
	public double LearningRate { get; set; } = 1e-4;
	public string BaseModelUrl { get; set; } = "";
	public string Made { get; set; } = "";
	/// <summary>Which reference pictures the set was made from; a stopped run only continues while these are unchanged.</summary>
	public string Sources { get; set; } = "";
}

/// <summary>
/// Builds a LoRA training set for one character from their reference pictures (card art and kept sheet pictures):
/// each picture as it is, the character cut out onto plain grey, a mirrored copy, and close-ups of the upper body and
/// face, every one with a caption that starts with the character's trigger word. Used by the local trainer only.
/// </summary>
public static class TrainingSet
{
	public const int MaxSide = 1024;

	public static string TriggerFor( CharacterSheet sheet ) =>
		"cs" + new string( (sheet.Id.Length > 0 ? sheet.Id : CharacterSheet.Slug( sheet.Name )).Where( char.IsLetterOrDigit ).ToArray() ).ToLowerInvariant();

	public static string ClassFor( CharacterSheet sheet )
	{
		var look = (sheet.Look ?? "").ToLowerInvariant();
		if ( look.Contains( "dragon" ) ) return "dragon";
		if ( look.Contains( "woman" ) || look.Contains( "girl" ) || look.Contains( " she " ) || look.Contains( "female" ) ) return "woman";
		if ( look.Contains( "man" ) || look.Contains( "male" ) || look.Contains( "knight" ) ) return "man";
		return "creature";
	}

	/// <summary>Fingerprint of the sheet's reference pictures (file names and what they show).</summary>
	public static string SourcesOf( CharacterSheet sheet ) => $"set{SetVersion}|" + string.Join( "|", sheet.Refs.Select( r => r.File + "=" + r.Shows ) );

	/// <summary>Bumped when the way training pictures are made changes, so older runs start over on the new set.</summary>
	public const int SetVersion = 2;

	/// <summary>
	/// A weapon close-up: left out of training. Weapons are stamped in 1:1 from their reference (stamp_weapon), and
	/// a LoRA that half-learns a blade paints warped swords and sword-like pillars everywhere.
	/// </summary>
	public static bool IsWeapon( string shows )
	{
		var t = (shows ?? "").ToLowerInvariant();
		return (t.Contains( "sword" ) || t.Contains( "blade" ) || t.Contains( "weapon" ) || t.Contains( "hilt" ) || t.Contains( "spear" ) || t.Contains( "axe" ) || t.Contains( "staff" ))
			&& !t.StartsWith( "card art" ) && !(t.Contains( "full body" ) || t.Contains( "portrait" ));
	}

	/// <summary>True for a reference that shows a detail (sword, weapon, emblem) rather than the character.</summary>
	public static bool IsCloseUp( string shows )
	{
		var t = (shows ?? "").ToLowerInvariant();
		return t.Contains( "up close" ) || t.Contains( "close-up" ) || t.Contains( "closeup" ) || t.Contains( "detail" )
			|| (!t.Contains( "full" ) && (t.Contains( "sword" ) || t.Contains( "blade" ) || t.Contains( "weapon" ) || t.Contains( "emblem" )));
	}

	/// <summary>Writes the training set (images/ with captions, config.json) into <paramref name="work"/>.</summary>
	public static TrainingConfig Export( ArtHome home, CharacterStore characters, CharacterSheet sheet, string work, IProgress<string> progress = null )
	{
		var sources = sheet.Refs.Select( r => (Path: characters.RefPath( sheet, r ), r.Shows) ).Where( s => File.Exists( s.Path ) ).ToList();
		if ( sources.Count == 0 )
			throw new InvalidOperationException( $"{sheet.Name} has no reference pictures yet. Add their card art (and keep a few good sheet pictures) first." );

		var trigger = TriggerFor( sheet );
		var cls = ClassFor( sheet );
		var cutoutModel = ModelCatalog.IsInstalled( home, ModelCatalog.Cutout ) ? ModelCatalog.PathOf( home, ModelCatalog.Cutout ) : null;
		if ( Directory.Exists( work ) )
			Directory.Delete( work, true );
		var images = Path.Combine( work, "images" );
		Directory.CreateDirectory( images );
		var look = ShortLook( sheet );
		// Name the weapon in captions so the LoRA keeps it apart from the character (it is stamped in later).
		var armed = $"{sheet.Look} {string.Join( " ", sheet.Must )}".ToLowerInvariant() is var all && (all.Contains( "sword" ) || all.Contains( "blade" ) || all.Contains( "weapon" ));
		if ( armed )
			look += ", holding a sword";
		var n = 0;

		void Save( SKBitmap picture, string caption )
		{
			n++;
			using var fitted = picture.Width > MaxSide || picture.Height > MaxSide ? Pictures.Fit( picture, MaxSide ) : picture.Copy();
			Pictures.SavePng( fitted, Path.Combine( images, $"{n:000}.png" ) );
			File.WriteAllText( Path.Combine( images, $"{n:000}.txt" ), caption );
		}

		foreach ( var (path, shows) in sources )
		{
			progress?.Report( $"Preparing {Path.GetFileName( path )}" );
			using var picture = Pictures.Load( path );
			var cleanShows = (shows ?? "").Trim();
			if ( cleanShows.StartsWith( "card art", StringComparison.OrdinalIgnoreCase ) )
				cleanShows = "";
			var what = cleanShows.Length == 0 ? "" : ", " + cleanShows;
			var lower = cleanShows.ToLowerInvariant();
			if ( lower.Contains( "portrait" ) || lower.Contains( "face" ) && !lower.Contains( "full" ) )
			{
				// Already a head-and-shoulders picture: no full-body or upper-body crops of it.
				Save( picture, $"{trigger} {cls}{what}, {look}" );
				using var flippedFace = Mirror( picture );
				Save( flippedFace, $"{trigger} {cls}{what}, {look}" );
				continue;
			}
			if ( IsWeapon( cleanShows ) )
			{
				progress?.Report( $"Leaving out {Path.GetFileName( path )} (weapons are stamped in exactly, not learned)" );
				continue;
			}
			if ( IsCloseUp( cleanShows ) )
			{
				// A weapon or detail close-up: kept whole (and mirrored), captioned as that detail only, never cropped
				// into "face" or "full body" pictures, so the LoRA doesn't learn a sword as their face.
				Save( picture, $"{trigger} {cls}{what}, close-up detail" );
				using var flipped = Mirror( picture );
				Save( flipped, $"{trigger} {cls}{what}, close-up detail" );
				continue;
			}
			Save( picture, $"{trigger} {cls}{what}, {look}" );
			using ( var mirrored = Mirror( picture ) )
				Save( mirrored, $"{trigger} {cls}{what}, {look}" );
			if ( cutoutModel is null )
				continue;
			using var cut = BackgroundRemover.Remove( picture, cutoutModel );
			using var trimmed = Video.CutInRenderer.Trim( cut );
			// Skip close-ups that are mostly empty (a sword crop etc. is kept whole above).
			if ( trimmed.Width < 64 || trimmed.Height < 64 )
				continue;
			var wide = trimmed.Width > trimmed.Height * 1.2;
			using ( var full = Studio.SheetCanvas( trimmed, (0, 1), wide ? 768 : 576, wide ? 576 : 768 ) )
				Save( full, $"{trigger} {cls}, full body, plain grey background, {look}" );
			using ( var upper = Studio.SheetCanvas( trimmed, (0, 0.6), 640, 640 ) )
				Save( upper, $"{trigger} {cls}, upper body, plain grey background, {look}" );
			using ( var face = Studio.SheetCanvas( trimmed, (0, 0.36), 512, 512, square: true ) )
				Save( face, $"{trigger} {cls}, face close-up, plain grey background, {look}" );
		}

		var config = new TrainingConfig
		{
			Character = sheet.Name,
			Trigger = trigger,
			Class = cls,
			Pictures = n,
			// CPU training: about 80 steps per picture, 800-1500 (a few hours on a desktop CPU).
			Steps = Math.Clamp( n * 80, 800, 1500 ),
			BaseModelUrl = ModelCatalog.Get( ModelCatalog.Checkpoint ).Urls[0],
			Made = DateTime.Now.ToString( "yyyy-MM-dd HH:mm" ),
			Sources = SourcesOf( sheet ),
		};
		File.WriteAllText( Path.Combine( work, "config.json" ), JsonSerializer.Serialize( config, new JsonSerializerOptions { WriteIndented = true } ) );
		return config;
	}

	/// <summary>The first part of their look (colours and main features), short enough for a caption.</summary>
	static string ShortLook( CharacterSheet sheet )
	{
		var parts = (sheet.Look ?? "").Split( ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
		return string.Join( ", ", parts.Take( 6 ) );
	}

	static SKBitmap Mirror( SKBitmap source )
	{
		var result = new SKBitmap( source.Width, source.Height, source.ColorType, source.AlphaType );
		using var canvas = new SKCanvas( result );
		canvas.Scale( -1, 1, source.Width / 2f, 0 );
		canvas.DrawBitmap( source, 0, 0 );
		return result;
	}

	/// <summary>
	/// Puts a trained LoRA file in models/loras/characters and sets it on the sheet with its trigger word,
	/// so every picture of the character uses it.
	/// </summary>
	public static string Install( ArtHome home, CharacterStore characters, CharacterSheet sheet, string loraFile, double weight = 0.8 )
	{
		if ( !File.Exists( loraFile ) )
			throw new FileNotFoundException( "No such LoRA file.", loraFile );
		var target = home.ModelPath( $"loras/characters/{sheet.Id}.safetensors" );
		Directory.CreateDirectory( Path.GetDirectoryName( target )! );
		if ( !string.Equals( Path.GetFullPath( loraFile ), Path.GetFullPath( target ), StringComparison.OrdinalIgnoreCase ) )
			File.Copy( loraFile, target, true );
		sheet.Lora = target;
		sheet.LoraWeight = weight;
		if ( string.IsNullOrWhiteSpace( sheet.LoraTrigger ) )
			sheet.LoraTrigger = TriggerFor( sheet );
		characters.Save( sheet );
		return target;
	}
}
