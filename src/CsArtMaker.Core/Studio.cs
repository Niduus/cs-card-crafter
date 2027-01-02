// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.Json;
using System.Text.RegularExpressions;
using CsArtMaker.Characters;
using CsArtMaker.Engine;
using CsArtMaker.Game;
using CsArtMaker.Imaging;
using CsArtMaker.Library;
using CsArtMaker.Prompting;
using CsArtMaker.Setup;
using SkiaSharp;

namespace CsArtMaker;

/// <summary>Make new pictures from a description.</summary>
public sealed class CreateRequest
{
	public string Description { get; set; } = "";
	public string Mastery { get; set; } = "";
	/// <summary>Character names; null = every character named in the description.</summary>
	public List<string> Characters { get; set; }
	/// <summary>card (the card art window), square, portrait, wide.</summary>
	public string Shape { get; set; } = "card";
	public int Count { get; set; } = 2;
	public long? Seed { get; set; }
	public bool Draft { get; set; }
	public int? Steps { get; set; }
	public double? Cfg { get; set; }
	/// <summary>Start from this picture (library id or file); Strength says how much may change.</summary>
	public string StartFrom { get; set; }
	public double Strength { get; set; } = 0.6;
	public GuideKind Guide { get; set; } = GuideKind.None;
	public string GuideImage { get; set; }
	public double GuideStrength { get; set; } = 0.85;
	/// <summary>Use the characters' reference pictures (when the look-alike models are installed).</summary>
	public bool UseReferences { get; set; } = true;
	/// <summary>Overrides every character's reference strength.</summary>
	public double? ReferenceStrength { get; set; }
	/// <summary>Extra reference pictures (library ids or files), e.g. a pose or a weapon close-up.</summary>
	public List<string> ExtraReferences { get; set; } = new();
	public string Avoid { get; set; } = "";
	public bool HouseStyle { get; set; } = true;
	/// <summary>Finish (enlarge + detail passes) right away. Null = the Settings default; drafts never finish.</summary>
	public bool? Finish { get; set; }
	/// <summary>Final long side in px for this run. Null = the Settings value.</summary>
	public int? FinalSize { get; set; }
	/// <summary>Paint on a plain backdrop and cut the subject out at the end (transparent PNG).</summary>
	public bool NoBackground { get; set; }
	public string By { get; set; } = "Niduus";
}

/// <summary>A Master Duel-style cut-in video from a picture of a character.</summary>
public sealed class CutInRequest
{
	/// <summary>The character picture (library id or file). Cut out automatically when it still has a background.</summary>
	public string Image { get; set; } = "";
	/// <summary>Scenery behind them (library id or file); null = the picture they were cut from; "none" = a Mastery void.</summary>
	public string Background { get; set; }
	public string Mastery { get; set; } = "";
	public string Title { get; set; } = "";
	public string Subtitle { get; set; } = "";
	public double Seconds { get; set; } = 3.2;
	/// <summary>720 or 1080 (frame height, 16:9).</summary>
	public int Height { get; set; } = 1080;
	public int Fps { get; set; } = 30;
	/// <summary>left or right.</summary>
	public string From { get; set; } = "left";
	public double Intensity { get; set; } = 0.8;
	/// <summary>WebM with transparency, to overlay in the game.</summary>
	public bool Transparent { get; set; }
	public string By { get; set; } = "Niduus";
}

/// <summary>Repaint one area of a picture (white in the mask), e.g. a hand with six fingers or a plain sword.</summary>
public sealed class FixRequest
{
	public string Image { get; set; } = "";
	public List<Shape> Area { get; set; } = new();
	/// <summary>A mask file instead of shapes (white = repaint).</summary>
	public string MaskFile { get; set; }
	/// <summary>What the area should show, e.g. "a hand with five fingers gripping the sword hilt".</summary>
	public string Description { get; set; } = "";
	public string Mastery { get; set; } = "";
	public List<string> Characters { get; set; }
	/// <summary>0.3 touch up .. 0.75 redraw.</summary>
	public double Strength { get; set; } = 0.55;
	public int Count { get; set; } = 2;
	public long? Seed { get; set; }
	public bool Draft { get; set; }
	public bool UseReferences { get; set; } = true;
	public double? ReferenceStrength { get; set; }
	public List<string> ExtraReferences { get; set; } = new();
	public string Avoid { get; set; } = "";
	/// <summary>Context around the area (pixels) the engine sees while painting it.</summary>
	public int Padding { get; set; } = 64;
	public string By { get; set; } = "Niduus";
}

/// <summary>One character in a composed scene: painted alone (1:1 with their sheet/LoRA), cut out and placed.</summary>
public sealed class ComposeFigure
{
	public string Character { get; set; } = "";
	/// <summary>Their pose and action, e.g. "standing, sword raised, looking left". Directions work as in Create.</summary>
	public string Description { get; set; } = "standing";
	/// <summary>An existing picture of them to use instead of painting one (cut out automatically).</summary>
	public string Picture { get; set; }
	/// <summary>Centre of their feet, as a fraction of the scene (0..1).</summary>
	public double X { get; set; } = 0.5;
	public double Y { get; set; } = 0.95;
	/// <summary>Their height as a fraction of the scene height.</summary>
	public double Height { get; set; } = 0.8;
	public bool Flip { get; set; }
	/// <summary>Drawing order: higher is in front.</summary>
	public int Layer { get; set; }
	public long? Seed { get; set; }
}

/// <summary>
/// A scene with several characters, made one by one so none of them blend into another: a background, each figure
/// painted alone and cut out, placed, shadowed and blended (only their outlines are repainted).
/// </summary>
public sealed class ComposeRequest
{
	/// <summary>The background: a library id/file, or empty to paint one from BackgroundDescription.</summary>
	public string Background { get; set; }
	public string BackgroundDescription { get; set; } = "";
	public string Mastery { get; set; } = "";
	public string Shape { get; set; } = "card";
	public List<ComposeFigure> Figures { get; set; } = new();
	/// <summary>0 = exact figure colours .. 1 = fully tinted by the scene's light (default 0.3).</summary>
	public double LightMatch { get; set; } = 0.3;
	/// <summary>Soft contact shadows under each figure.</summary>
	public bool Shadows { get; set; } = true;
	/// <summary>Repaint a thin band around each figure so it sits in the scene (never the figure itself).</summary>
	public bool BlendEdges { get; set; } = true;
	public bool Draft { get; set; }
	public bool? Finish { get; set; }
	public string By { get; set; } = "Niduus";
}

/// <summary>Put a character's real weapon into a picture, unchanged (see <see cref="Studio.StampWeapon"/>).</summary>
public sealed class StampRequest
{
	public string Image { get; set; } = "";
	public string Character { get; set; } = "";
	/// <summary>The weapon picture: ref:N, a file or library id; empty = the character's full-weapon reference.</summary>
	public string Reference { get; set; } = "";
	/// <summary>Where the hilt (grip end) and the tip go, in picture pixels.</summary>
	public SKPoint Hilt { get; set; }
	public SKPoint Tip { get; set; }
	/// <summary>Areas that stay on top of the weapon (fingers around the grip).</summary>
	public List<Box> Keep { get; set; } = new();
	/// <summary>0 = exact reference colours .. 1 = fully tinted by the scene's light (default 0.25).</summary>
	public double ColourMatch { get; set; } = 0.25;
	/// <summary>Repaint only a thin seam around the weapon so it sits in the picture (its design is never repainted).</summary>
	public bool BlendSeam { get; set; } = true;
	/// <summary>Swap which end of the reference is the hilt (when the automatic guess is wrong).</summary>
	public bool SwapEnds { get; set; }
	/// <summary>Seen at an angle: tip end width vs hilt end (below 1 = pointing away, above 1 = toward the viewer).</summary>
	public double TipScale { get; set; } = 1;
	/// <summary>Mid-slash: degrees of fading swing trail behind the weapon, turned around the hilt (sign = direction).</summary>
	public double Swing { get; set; }
	public string By { get; set; } = "Niduus";
}

/// <summary>Redo a picture loosely (variation) or at a bigger size with added detail (finish).</summary>
public sealed class ReworkRequest
{
	public string Image { get; set; } = "";
	/// <summary>vary or finish.</summary>
	public string Kind { get; set; } = "vary";
	/// <summary>A new description; empty keeps the original prompts.</summary>
	public string Description { get; set; } = "";
	public string Mastery { get; set; } = "";
	public List<string> Characters { get; set; }
	public double Strength { get; set; } = 0.45;
	/// <summary>Finish only: how much bigger (1.5 .. 2).</summary>
	/// <summary>finish: final size as a multiple of the picture. Null = the Settings value.</summary>
	public double? Scale { get; set; }
	/// <summary>finish: detail pass strength. Null = the Settings value.</summary>
	public double? DetailStrength { get; set; }
	/// <summary>finish: final long side in px. Wins over Scale. Null = Scale or the Settings value.</summary>
	public int? FinalSize { get; set; }
	public int Count { get; set; } = 1;
	public long? Seed { get; set; }
	public bool Draft { get; set; }
	public bool UseReferences { get; set; }
	public string By { get; set; } = "Niduus";
}

/// <summary>Make character sheet pictures (views) for one character, quickly (no finishing).</summary>
public sealed class SheetRequest
{
	public string Character { get; set; } = "";
	/// <summary>SheetViews ids: front, back, side, face, weapon, outfit.</summary>
	public List<string> Views { get; set; } = new() { "front", "back", "face" };
	public int Count { get; set; } = 1;
	public long? Seed { get; set; }
	public bool UseReferences { get; set; } = true;
	/// <summary>Extra words, e.g. "new spiked pauldrons".</summary>
	public string Extra { get; set; } = "";
	/// <summary>Rough 6-step drafts (LCM), for trying a change in seconds.</summary>
	public bool Draft { get; set; }
	/// <summary>
	/// Start each view from the character's card art (cut out onto the plain backdrop) instead of from noise, so
	/// the real armour, colours and face carry over. Front, face and outfit stay closest; back and side are redrawn more.
	/// </summary>
	public bool FromCardArt { get; set; } = true;
	public string By { get; set; } = "Niduus";
}

public sealed class StudioResult
{
	public List<ArtRecord> Records { get; } = new();
	public List<string> Warnings { get; } = new();
	public string Prompt { get; set; } = "";
	public string NegativePrompt { get; set; } = "";
	public TimeSpan Took { get; set; }
	public string EngineLog { get; set; } = "";
}

/// <summary>
/// The Art Maker's actions, shared by the window and the Claude helper: create, fix an area, vary, finish,
/// use as card art, and the reference and guide helpers. Each result is stored in the library with its record.
/// </summary>
public sealed partial class Studio
{
	public ArtHome Home { get; }
	public CharacterStore Characters { get; }
	public ArtLibrary Library { get; }

	public Studio( ArtHome home )
	{
		Home = home;
		Characters = new CharacterStore( home );
		Library = new ArtLibrary( home );
	}

	public GameCards Game()
	{
		var folder = GameCards.Find( ArtSettings.Load( Home ).GameFolder );
		return folder is null ? null : new GameCards( folder );
	}

	// ---------------------------------------------------------------- create

	public async Task<StudioResult> Create( CreateRequest r, IProgress<EngineProgress> progress, CancellationToken cancel )
	{
		var result = new StudioResult();
		var cast = Cast( r.Description, r.Characters, result );
		if ( NanoBanana.Active( Home ) )
			return await CreateNano( r, cast, result, progress, cancel );
		if ( NanoBanana.ChosenWithoutKey( Home ) )
			result.Warnings.Add( $"{NanoName} is chosen in Settings but no Google API key is saved, so this was painted on this PC." );
		var q = Quality();
		var sceneText = Directions.Rewrite( r.Description, cast );
		var built = PromptBuilder.Build( sceneText, r.Mastery, cast, StyleRules.Load( Home ), r.HouseStyle, r.NoBackground ? 0 : q.Pop );
		var (w, h) = q.SizeFor( r.Shape );
		var cutout = r.NoBackground;
		if ( cutout && !ModelCatalog.IsInstalled( Home, ModelCatalog.Cutout ) )
		{
			result.Warnings.Add( "No background needs the Background remover (Setup). Painted with a background instead." );
			cutout = false;
		}
		var job = new GenerateJob
		{
			// A plain backdrop makes the cut-out clean, especially for dark wings and hair.
			Prompt = cutout ? $"{built.Positive}, {PlainBackdrop}" : built.Positive,
			NegativePrompt = Join( built.Negative, cutout ? Join( r.Avoid, "scenery, landscape, busy background" ) : r.Avoid ),
			Width = w,
			Height = h,
			Draft = r.Draft,
			Steps = r.Steps ?? (r.Draft ? 6 : q.Steps),
			Cfg = r.Cfg ?? (r.Draft ? 1.5 : q.Cfg),
			Sampler = q.Sampler,
			Scheduler = q.Scheduler,
			Attention = q.Attention,
			Seeds = Seeds( r.Seed, r.Count ),
		};
		if ( !string.IsNullOrWhiteSpace( r.StartFrom ) )
		{
			job.InitImage = Library.Resolve( r.StartFrom );
			job.Strength = r.Strength;
			// Keep the start picture's shape (same pixel count as the chosen shape): a portrait start painted at
			// card shape was cropped, cutting her head off.
			(job.Width, job.Height) = KeepShape( job.InitImage, w, h );
		}
		if ( r.Guide != GuideKind.None )
		{
			job.Guide = r.Guide;
			job.GuideImage = Library.Resolve( r.GuideImage );
			job.GuideStrength = r.GuideStrength;
		}
		// Two or more characters: one shared look-alike/LoRA pass melts them into one hybrid. Instead the scene is
		// painted first with a place (and, when installed, a standing pose) for each of them and no references,
		// then each character's column is repainted with only their own sheet, references and LoRA.
		var group = cast.Count >= 2 && cast.Count <= 4 && r.Guide == GuideKind.None && string.IsNullOrWhiteSpace( r.StartFrom ) && !Directions.IsInteraction( r.Description );
		var interact = cast.Count >= 2 && !group && Directions.IsInteraction( r.Description ) && r.Guide == GuideKind.None && string.IsNullOrWhiteSpace( r.StartFrom );
		if ( interact )
		{
			// Characters doing something together: the action leads the prompt, no shared look-alike (it would fuse
			// them); afterwards each character's area is repainted with only their own sheet (Mark area to fix).
			job.Prompt = $"({sceneText.Trim().TrimEnd( '.' )}:1.3), {cast.Count} different people, {built.Positive}";
			job.NegativePrompt = Join( Join( built.Negative, "(merged characters, fused bodies, one person, hybrid:1.4)" ), r.Avoid );
			result.Warnings.Add( "Characters interacting: painted the action first without look-alike pictures (they would fuse the characters). For an exact look, mark each character's area and fix it with only that character." );
		}
		var columns = new List<Box>();
		if ( group )
		{
			var scene = PromptBuilder.Build( sceneText, r.Mastery, Array.Empty<CharacterSheet>(), StyleRules.Load( Home ), r.HouseStyle, r.NoBackground ? 0 : q.Pop );
			var places = cast.Count == 2 ? new[] { "on the left", "on the right" }
				: cast.Count == 3 ? new[] { "on the left", "in the middle", "on the right" } : new[] { "far left", "left of centre", "right of centre", "far right" };
			var who = cast.Select( ( c, i ) => $"{places[i]}: {ShortLook( c )}" );
			var numbers = new[] { "", "", "two", "three", "four" };
			job.Prompt = $"{numbers[cast.Count]} separate characters standing side by side, {string.Join( "; ", who )}, {scene.Positive}" + (cutout ? $", {PlainBackdrop}" : "");
			job.NegativePrompt = Join( Join( built.Negative, "(merged characters, fused bodies, one person, single character, hybrid:1.4)" ), r.Avoid );
			var colW = w / (double)cast.Count;
			for ( var i = 0; i < cast.Count; i++ )
			{
				var x0 = (int)Math.Max( 0, i * colW - colW * 0.08 );
				var x1 = (int)Math.Min( w, (i + 1) * colW + colW * 0.08 );
				columns.Add( new Box( x0, 0, x1 - x0, h ) );
			}
			if ( ModelCatalog.IsInstalled( Home, ModelCatalog.ControlPose ) )
			{
				var guideFolder = Path.Combine( Home.Inputs, ArtLibrary.NewId() + "-group" );
				Directory.CreateDirectory( guideFolder );
				using var pose = Drawings.Pose( w, h, Enumerable.Range( 0, cast.Count ).Select( i => Drawings.Standing( i * colW, (i + 1) * colW, h ) ) );
				var posePath = Path.Combine( guideFolder, "pose.png" );
				Pictures.SavePng( pose, posePath );
				job.Guide = GuideKind.Pose;
				job.GuideImage = posePath;
				job.GuideStrength = 0.8;
			}
		}
		else
		{
			if ( !interact )
				AddReferences( job, cast, r.UseReferences, r.ReferenceStrength, r.ExtraReferences, result );
			AddLoras( job, cast );
		}

		var finish = !r.Draft && (r.Finish ?? q.FinishNew);
		var clean = q.CleanCorners && !cutout;
		if ( r.FinalSize is int fs && fs > 0 )
		{
			q.FinalSize = fs;
			q = q.Clamped();
		}
		var count = job.Seeds.Count;
		var plan = new JobPlan( progress, JobPlan.Work( w, h, job.Steps ) * count
			+ (group ? count * cast.Count * JobPlan.Work( 640, 640, job.Steps ) : 0)
			+ (clean ? count * CornerWork( q ) : 0)
			+ (finish ? count * FinishWork( q, w, h ) : 0) );
		await Run( job, result, plan.Stage( count > 1 ? "Painting" : "Painting", JobPlan.Work( w, h, job.Steps ) * count ), cancel, ( file, seed ) => new ArtRecord
		{
			Kind = string.IsNullOrWhiteSpace( r.StartFrom ) ? "create" : "vary",
			Parent = r.StartFrom ?? "",
			By = r.By,
			Description = r.Description,
		}, keepCharacters: cast.Select( c => c.Name ).ToList() );

		var bases = result.Records.ToList();
		if ( group )
		{
			// Each character gets their own repaint, with only their sheet, references and LoRA.
			for ( var b = 0; b < bases.Count; b++ )
			{
				var current = bases[b];
				for ( var i = 0; i < cast.Count; i++ )
				{
					var col = columns[i];
					var fixedUp = await Fix( new FixRequest
					{
						Image = current.Id,
						Area = new() { new Shape { Kind = "rect", Points = new() { col.X, col.Y, col.Width, col.Height } } },
						Description = $"{cast[i].Name}, {r.Description}".TrimEnd( ',', ' ' ),
						Mastery = r.Mastery,
						Characters = new() { cast[i].Name },
						Strength = r.Draft ? 0.7 : 0.62,
						Count = 1,
						Seed = current.Seed + i + 1,
						Draft = r.Draft,
						UseReferences = r.UseReferences,
						ReferenceStrength = r.ReferenceStrength,
						Avoid = Join( r.Avoid, string.Join( ", ", cast.Where( ( _, k ) => k != i ).Select( o => o.Name ) ) ),
						Padding = 32,
						By = r.By,
					}, plan.Stage( $"Painting {cast[i].Name}" + (bases.Count > 1 ? $" (picture {b + 1})" : ""), JobPlan.Work( 640, 640, job.Steps ) ), cancel );
					result.Warnings.AddRange( fixedUp.Warnings );
					if ( fixedUp.Records.Count > 0 )
						current = fixedUp.Records[0];
				}
				bases[b] = current;
			}
			result.Records.Clear();
			result.Records.AddRange( bases );
			result.Warnings.Add( "Group scene: painted with a place for each character, then each one repainted with only their own sheet and references." );
		}
		if ( clean )
		{
			for ( var i = 0; i < bases.Count; i++ )
				await CleanCorners( bases[i], r.Mastery, plan, bases.Count > 1 ? $" ({i + 1} of {bases.Count})" : "", cancel, result, r.Draft );
		}
		if ( finish )
		{
			result.Records.Clear();
			for ( var i = 0; i < bases.Count; i++ )
			{
				var label = bases.Count > 1 ? $" (picture {i + 1} of {bases.Count})" : "";
				result.Records.Add( await Enhance( bases[i], bases[i].Prompt, bases[i].NegativePrompt, q, q.Scale, job.Loras, r.By, plan, label, cancel, result ) );
			}
			result.Warnings.Add( $"First pictures (before finishing): {string.Join( ", ", bases.Select( b => b.Id ) )}" );
		}
		if ( !group )
			await FaceAll( result, cast, r.Draft, progress, cancel, r.By );
		await ScrubAll( result, progress, cancel );
		if ( cutout )
		{
			var painted = result.Records.ToList();
			result.Records.Clear();
			for ( var i = 0; i < painted.Count; i++ )
			{
				progress?.Report( new EngineProgress { Stage = $"Removing the background ({i + 1} of {painted.Count})", Overall = 0.99 } );
				result.Records.Add( await Task.Run( () => RemoveBackground( painted[i].Id, r.By ), cancel ) );
			}
			result.Warnings.Add( $"With background: {string.Join( ", ", painted.Select( b => b.Id ) )}" );
		}
		return result;
	}

	/// <summary>
	/// Trains LoRAs for the named characters (or "all" without one), one after another, on the CPU.
	/// Each finished one is installed on its sheet right away, so a cancelled overnight run keeps what finished.
	/// </summary>
	public async Task<StudioResult> TrainCharacters( List<string> names, IProgress<EngineProgress> progress, CancellationToken cancel, int? steps = null )
	{
		var result = new StudioResult();
		var started = DateTime.UtcNow;
		var sheets = names.Any( n => n.Equals( "all", StringComparison.OrdinalIgnoreCase ) )
			? Characters.All().Where( c => string.IsNullOrWhiteSpace( c.Lora ) || !File.Exists( c.Lora ) )
				// One that was paused or cut off part-way continues first.
				.OrderByDescending( c => File.Exists( Path.Combine( Home.Root, "training", c.Id, "resume.pt" ) ) ).ToList()
			: names.Select( n => Characters.Find( n ) ?? throw new ArgumentException( $"No character sheet for \"{n}\"." ) ).ToList();
		for ( var i = 0; i < sheets.Count; i++ )
		{
			var outer = progress;
			var index = i;
			var each = new Progress<EngineProgress>( p => outer?.Report( p with
			{
				Stage = sheets.Count > 1 ? $"{p.Stage} ({index + 1} of {sheets.Count})" : p.Stage,
				Overall = p.Overall >= 0 ? (index + p.Overall) / sheets.Count : -1,
			} ) );
			try
			{
				var sheet = sheets[i];
				var path = await Training.LocalTrainer.Train( Home, Characters, sheet, each, cancel,
					( lora, step, total, trigger, weight ) => TestLora( sheet, lora, trigger, weight, step, total, result, cancel ), steps );
				result.Warnings.Add( $"{sheets[i].Name}: LoRA trained and installed ({Path.GetFileName( path )})." );
			}
			catch ( Exception e ) when ( e is not OperationCanceledException )
			{
				result.Warnings.Add( $"{sheets[i].Name}: {e.Message}" );
				Home.Log( $"training {sheets[i].Name}: {e}" );
			}
		}
		result.Took = DateTime.UtcNow - started;
		return result;
	}

	/// <summary>
	/// Paints the training test pictures for one checkpoint: the same two prompts and seeds every time (full figure
	/// and face), from text and the LoRA only (no reference pictures, no card art), so what shows is what the LoRA
	/// has learned so far. Kind "training-test", Note "step N/M".
	/// </summary>
	public async Task TestLora( CharacterSheet sheet, string lora, string trigger, double weight, int step, int steps, StudioResult into, CancellationToken cancel )
	{
		var probe = JsonSerializer.Deserialize<CharacterSheet>( JsonSerializer.Serialize( sheet ) )!;
		probe.Lora = lora;
		probe.LoraWeight = weight;
		probe.LoraTrigger = trigger;
		var q = Quality();
		var seed = 1000L + Math.Abs( sheet.Id.GetHashCode( StringComparison.Ordinal ) % 100000 );
		var percent = (int)Math.Round( 100.0 * step / Math.Max( 1, steps ) );
		foreach ( var view in new[] { SheetViews.Get( "front" ), SheetViews.Get( "face" ) }.Where( v => v is not null ) )
		{
			cancel.ThrowIfCancellationRequested();
			// Same clean sheet style as sheet pictures (no house smoke or scenery), so tests show the character only.
			var built = PromptBuilder.Build( $"{sheet.Name}, {view!.Words}, {SheetViews.Backdrop}", "None", new[] { probe }, StyleRules.Load( Home ), houseStyle: false );
			var (w, h) = q.SizeFor( view.Shape );
			var job = new GenerateJob
			{
				Prompt = built.Positive + ", " + SheetViews.Style,
				NegativePrompt = Join( built.Negative, SheetViews.Avoid + ", (extra swords, sword pillars, posts, poles, buildings:1.3)" ),
				Width = w,
				Height = h,
				Steps = q.Steps,
				Cfg = q.Cfg,
				Sampler = q.Sampler,
				Scheduler = q.Scheduler,
				Attention = q.Attention,
				Seeds = new List<long> { seed },
			};
			job.Loras.Add( new LoraUse( lora, weight ) );
			// The full-figure test stands on the same stick figure every time: two arms, two legs, whole body.
			if ( SheetViews.IsBody( view.Id ) && ModelCatalog.IsInstalled( Home, ModelCatalog.ControlPose ) )
			{
				using var pose = Drawings.Pose( w, h, new[] { Drawings.Standing( w * 0.2, w * 0.8, h, view.Id ) } );
				job.Guide = GuideKind.Pose;
				job.GuideImage = SaveInput( pose, $"test-{sheet.Id}-{view.Id}-pose" );
				job.GuideStrength = 0.9;
			}
			var result = new StudioResult();
			await Run( job, result, null, cancel, ( file, s2 ) => new ArtRecord
			{
				Kind = "training-test",
				By = "trainer",
				Description = $"{sheet.Name}: training test, {view.Name}, {percent}% (step {step} of {steps})",
				Mastery = sheet.Mastery,
				Note = $"step {step}/{steps}",
			}, keepCharacters: new List<string> { sheet.Name } );
			lock ( into )
			{
				into.Records.AddRange( result.Records );
				into.Warnings.Add( $"{sheet.Name} test at {percent}% ({view.Name}): {string.Join( ", ", result.Records.Select( r => r.Id ) )}" );
			}
		}
	}

	/// <summary>Words that ask for a plain studio backdrop (no background / sheet pictures).</summary>
	public const string PlainBackdrop = "isolated on a plain flat light grey background, full figure, no scenery";

	/// <summary>
	/// Renders a cut-in video (2.5D: the cut-out character flies in over the blurred scenery with Mastery effects and
	/// the name). CPU only, about 10-30 s for a 1080p clip. Saves the video plus a poster frame as a "cutin" record.
	/// </summary>
	public async Task<StudioResult> MakeCutIn( CutInRequest r, IProgress<EngineProgress> progress, CancellationToken cancel )
	{
		var result = new StudioResult();
		var started = DateTime.UtcNow;
		var ffmpeg = Video.FfmpegSetup.Find( Home ) ?? throw new InvalidOperationException( "Cut-in videos need the Video encoder (FFmpeg). Get it on the Setup tab." );
		var path = Library.Resolve( r.Image );
		if ( path is null || !File.Exists( path ) )
			throw new FileNotFoundException( $"No picture called {r.Image}." );
		var record = Library.Get( r.Image );

		// The character, cut out (once) if the picture still has its background.
		progress?.Report( new EngineProgress { Stage = "Preparing the character", Overall = 0.01 } );
		using var picture = Pictures.Load( path );
		SKBitmap subject;
		string sourcePath = null;
		if ( HasTransparency( picture ) )
		{
			subject = picture.Copy();
			var parent = record is not null && !string.IsNullOrWhiteSpace( record.Parent ) ? Library.Resolve( record.Parent ) : null;
			sourcePath = parent is not null && File.Exists( parent ) ? parent : null;
		}
		else
		{
			// Reuse a cut-out made from this picture before.
			var cut = record is null ? null : Library.List( 2000 ).FirstOrDefault( c => c.Kind == "cutout" && c.Parent == record.Id && File.Exists( Library.PngPath( c ) ) );
			if ( cut is null )
			{
				cut = await Task.Run( () => RemoveBackground( path, r.By ), cancel );
				result.Warnings.Add( $"Cut out the character first: {cut.Id}" );
			}
			subject = Pictures.Load( Library.PngPath( cut ) );
			sourcePath = path;
		}

		SKBitmap background = null;
		SKBitmap hole = null;
		if ( !string.Equals( r.Background, "none", StringComparison.OrdinalIgnoreCase ) )
		{
			var bgPath = string.IsNullOrWhiteSpace( r.Background ) ? sourcePath : Library.Resolve( r.Background );
			if ( bgPath is not null && File.Exists( bgPath ) )
			{
				background = Pictures.Load( bgPath );
				if ( bgPath == sourcePath && background.Width == subject.Width && background.Height == subject.Height )
					hole = subject;
			}
		}

		var height = r.Height >= 1080 ? 1080 : 720;
		var width = height * 16 / 9;
		var transparent = r.Transparent;
		var mastery = string.IsNullOrWhiteSpace( r.Mastery ) ? record?.Mastery ?? "" : r.Mastery;
		var spec = new Video.CutInSpec
		{
			Subject = subject,
			Background = transparent ? null : background,
			BackgroundHole = hole,
			Mastery = mastery,
			Title = r.Title ?? "",
			Subtitle = r.Subtitle ?? "",
			Width = width,
			Height = height,
			Fps = Math.Clamp( r.Fps, 24, 60 ),
			Seconds = Math.Clamp( r.Seconds, 1.5, 8 ),
			From = r.From,
			Intensity = Math.Clamp( r.Intensity, 0, 1 ),
			Transparent = transparent,
			Font = TitleFont(),
		};
		var id = ArtLibrary.NewId();
		var poster = new ArtRecord
		{
			Id = id,
			Kind = "cutin",
			Parent = record?.Id ?? path,
			By = r.By,
			Description = string.IsNullOrWhiteSpace( r.Title ) ? $"Cut-in of {record?.Description}" : $"Cut-in: {r.Title}",
			Mastery = mastery,
			Characters = record?.Characters.ToList() ?? new(),
		};
		var videoPath = Path.ChangeExtension( Library.PngPath( poster ), transparent ? ".webm" : ".mp4" );

		await Task.Run( () =>
		{
			using var renderer = new Video.CutInRenderer( spec );
			using var frame = new SKBitmap( width, height, SKColorType.Rgba8888, SKAlphaType.Premul );
			using var encoder = new Video.VideoEncoder( ffmpeg, videoPath, width, height, spec.Fps, transparent );
			var frames = renderer.FrameCount;
			var posterAt = Math.Min( frames - 1, (int)(spec.Fps * 1.6) );
			for ( var i = 0; i < frames; i++ )
			{
				cancel.ThrowIfCancellationRequested();
				renderer.Render( i, frame );
				encoder.Write( frame );
				if ( i == posterAt )
					Library.Add( poster, frame );
				var elapsed = (DateTime.UtcNow - started).TotalSeconds;
				progress?.Report( new EngineProgress { Stage = "Rendering the cut-in", Step = i + 1, Steps = frames, Image = 1, Images = 1, Overall = 0.05 + 0.9 * (i + 1) / frames, Elapsed = elapsed } );
			}
			progress?.Report( new EngineProgress { Stage = "Saving the video", Overall = 0.97, Elapsed = (DateTime.UtcNow - started).TotalSeconds } );
			encoder.Finish();
		}, cancel );

		subject.Dispose();
		background?.Dispose();
		poster.Video = videoPath;
		poster.Seconds = (DateTime.UtcNow - started).TotalSeconds;
		poster.Note = $"{Path.GetFileName( videoPath )}, {width}x{height}, {spec.Seconds:0.#} s";
		Library.Save( poster );
		result.Records.Add( poster );
		result.Took = DateTime.UtcNow - started;
		return result;
	}

	static bool HasTransparency( SKBitmap bitmap )
	{
		using var rgba = bitmap.Copy( SKColorType.Rgba8888 );
		var px = rgba.GetPixelSpan();
		var clear = 0;
		var total = 0;
		for ( var i = 3; i < px.Length; i += 4 * 7 )
		{
			total++;
			if ( px[i] < 200 )
				clear++;
		}
		return clear > total / 50;
	}

	/// <summary>The card title font from the game folder (Sherlock Vintage) when it can be found, else a bold serif.</summary>
	SKTypeface TitleFont()
	{
		try
		{
			var game = Game();
			if ( game is not null && Directory.Exists( game.Assets ) )
			{
				var file = Directory.EnumerateFiles( game.Assets, "*.*", SearchOption.AllDirectories )
					.Where( f => f.EndsWith( ".ttf", StringComparison.OrdinalIgnoreCase ) || f.EndsWith( ".otf", StringComparison.OrdinalIgnoreCase ) )
					.FirstOrDefault( f => Path.GetFileName( f ).Contains( "sherlock", StringComparison.OrdinalIgnoreCase ) );
				if ( file is not null )
					return SKTypeface.FromFile( file );
			}
		}
		catch ( Exception e )
		{
			Home.Log( "title font: " + e.Message );
		}
		return null;
	}

	/// <summary>
	/// Cuts the subject out of a library picture (or file) and saves a transparent PNG as a new "cutout" record.
	/// Runs on the CPU in a few seconds, so it can follow any picture.
	/// </summary>
	public ArtRecord RemoveBackground( string image, string by = "Niduus" )
	{
		if ( !ModelCatalog.IsInstalled( Home, ModelCatalog.Cutout ) )
			throw new InvalidOperationException( "The Background remover isn't installed yet. Get it in Setup." );
		var path = Library.Resolve( image );
		if ( path is null || !File.Exists( path ) )
			throw new FileNotFoundException( $"No picture called {image}." );
		var parent = Library.Get( image );
		using var source = SKBitmap.Decode( path ) ?? throw new InvalidDataException( $"{image} isn't a picture." );
		var started = DateTime.Now;
		using var cut = BackgroundRemover.Remove( source, ModelCatalog.PathOf( Home, ModelCatalog.Cutout ) );
		var record = new ArtRecord
		{
			Kind = "cutout",
			Parent = parent?.Id ?? path,
			By = by,
			Description = parent?.Description ?? "",
			Mastery = parent?.Mastery ?? "",
			Characters = parent?.Characters.ToList() ?? new(),
			Prompt = parent?.Prompt ?? "",
			NegativePrompt = parent?.NegativePrompt ?? "",
			Seed = parent?.Seed ?? 0,
			Width = cut.Width,
			Height = cut.Height,
			Seconds = (DateTime.Now - started).TotalSeconds,
			Note = "transparent background",
		};
		return Library.Add( record, cut );
	}

	/// <summary>
	/// Puts the character's real weapon into a picture, pixel for pixel: cut out of its reference (ISNet, or the
	/// reference's own transparency), turned and scaled so its hilt and tip land on the given points, drawn in, then
	/// only a thin seam around it is repainted so it sits in the light. The weapon's design is never repainted.
	/// </summary>
	public async Task<StudioResult> StampWeapon( StampRequest r, IProgress<EngineProgress> progress, CancellationToken cancel )
	{
		var result = new StudioResult();
		var sheet = Characters.Find( r.Character ) ?? throw new ArgumentException( $"No character sheet for \"{r.Character}\"." );
		var weaponPath = WeaponReference( sheet, r.Reference );
		var sourcePath = Library.Resolve( r.Image ) ?? throw new FileNotFoundException( $"No picture called {r.Image}." );
		var parent = Library.Get( r.Image );
		using var source = Pictures.Load( sourcePath );
		using var weapon = SKBitmap.Decode( weaponPath ) ?? throw new InvalidDataException( "The weapon reference isn't a picture." );
		using var cut = HasTransparency( weapon ) ? weapon.Copy( SKColorType.Rgba8888 ) : CutWeapon( weapon );
		var (refHilt, refTip) = WeaponStamp.Axis( cut );
		if ( r.SwapEnds )
			(refHilt, refTip) = (refTip, refHilt);
		var fit = WeaponStamp.Fit( refHilt, refTip, r.Hilt, r.Tip, r.TipScale );
		var (placed, mask) = WeaponStamp.Place( source, cut, fit, r.ColourMatch, r.Keep, r.Swing, r.Hilt );
		using ( mask )
		using ( placed )
		{
			var stamped = Library.Add( new ArtRecord
			{
				Kind = "weapon",
				Parent = parent?.Id ?? sourcePath,
				By = r.By,
				Description = parent?.Description ?? "",
				Mastery = parent?.Mastery ?? "",
				Characters = parent?.Characters.ToList() ?? new() { sheet.Name },
				Prompt = parent?.Prompt ?? "",
				NegativePrompt = parent?.NegativePrompt ?? "",
				Seed = parent?.Seed ?? 0,
				Note = $"{sheet.Name}'s weapon stamped from {Path.GetFileName( weaponPath )}",
			}, placed );
			result.Records.Add( stamped );
			if ( !r.BlendSeam )
				return result;

			var inputs = Path.Combine( Home.Inputs, ArtLibrary.NewId() + "-seam" );
			Directory.CreateDirectory( inputs );
			using var seam = WeaponStamp.Seam( mask );
			var seamFile = Path.Combine( inputs, "seam.png" );
			Pictures.SavePng( seam, seamFile );
			var blend = await Fix( new FixRequest
			{
				Image = stamped.Id,
				MaskFile = seamFile,
				Description = $"{sheet.Name}'s sword edge blending into the scene's light, glow and shadow",
				Characters = new() { sheet.Name },
				Strength = 0.3,
				Count = 1,
				Seed = parent?.Seed,
				UseReferences = false,
				Padding = 24,
				By = r.By,
			}, progress, cancel );
			// The seam repaint can't reach inside the weapon; put the exact weapon back on top to be sure.
			foreach ( var rec in blend.Records )
			{
				var file = Library.PngPath( rec );
				using var blended = Pictures.Load( file );
				using var exact = KeepInside( blended, placed, mask );
				Pictures.SavePng( exact, file );
				rec.Kind = "weapon";
				rec.Note = $"{sheet.Name}'s weapon stamped, seam blended";
				Library.Save( rec );
				result.Records.Add( rec );
			}
			result.Warnings.AddRange( blend.Warnings );
		}
		return result;
	}

	// ---------------------------------------------------------------- compose (several characters, one by one)

	/// <summary>
	/// Makes a scene of several characters one by one: each figure is painted ALONE with only their own sheet,
	/// references and LoRA (so nobody blends into anyone), cut out, scaled and placed on the background, given a
	/// soft contact shadow and a gentle tint toward the scene's light, then only a thin band around each outline is
	/// repainted so they sit in it. Faces, outfits and weapons inside the outlines are never repainted.
	/// </summary>
	public async Task<StudioResult> Compose( ComposeRequest r, IProgress<EngineProgress> progress, CancellationToken cancel )
	{
		var result = new StudioResult();
		var started = DateTime.UtcNow;
		if ( r.Figures.Count == 0 )
			throw new ArgumentException( "Add at least one character to the scene." );
		var online = NanoBanana.Active( Home );
		if ( !online && !ModelCatalog.IsInstalled( Home, ModelCatalog.Cutout ) )
			throw new InvalidOperationException( "Composing needs the Background remover (Setup tab) to cut each character out." );

		// 1. Background.
		string backgroundId = r.Background;
		if ( string.IsNullOrWhiteSpace( backgroundId ) )
		{
			progress?.Report( new EngineProgress { Stage = "Painting the background", Overall = -1 } );
			var bg = await Create( new CreateRequest
			{
				Description = string.IsNullOrWhiteSpace( r.BackgroundDescription ) ? "an empty scenic landscape, no people" : r.BackgroundDescription + ", no people, empty scene",
				Mastery = r.Mastery,
				Characters = new(),
				Shape = r.Shape,
				Count = 1,
				Draft = r.Draft,
				Finish = false,
				Avoid = "people, person, character, figure, crowd",
				By = r.By,
			}, progress, cancel );
			result.Warnings.AddRange( bg.Warnings );
			backgroundId = bg.Records.FirstOrDefault()?.Id ?? throw new InvalidOperationException( "The background couldn't be painted." );
		}
		var bgPath = Library.Resolve( backgroundId ) ?? throw new FileNotFoundException( $"No picture called {backgroundId}." );
		using var background = Pictures.Load( bgPath );

		// 2. Each figure alone, cut out.
		var cutouts = new List<(ComposeFigure Figure, SKBitmap Cut)>();
		try
		{
			foreach ( var f in r.Figures.OrderBy( f => f.Layer ) )
			{
				cancel.ThrowIfCancellationRequested();
				string pictureId = f.Picture;
				if ( string.IsNullOrWhiteSpace( pictureId ) )
				{
					progress?.Report( new EngineProgress { Stage = $"Painting {f.Character} alone", Overall = -1 } );
					var made = await Create( new CreateRequest
					{
						Description = $"{f.Character}, {f.Description}, full body",
						Mastery = r.Mastery,
						Characters = new() { f.Character },
						Shape = "portrait",
						Count = 1,
						Seed = f.Seed,
						Draft = r.Draft,
						Finish = false,
						NoBackground = true,
						By = r.By,
					}, progress, cancel );
					result.Warnings.AddRange( made.Warnings );
					pictureId = made.Records.FirstOrDefault()?.Id ?? throw new InvalidOperationException( $"{f.Character} couldn't be painted." );
					result.Warnings.Add( $"{f.Character}: {pictureId}" );
				}
				var path = Library.Resolve( pictureId ) ?? throw new FileNotFoundException( $"No picture called {pictureId}." );
				using var pic = Pictures.Load( path );
				var cut = HasTransparency( pic ) ? pic.Copy( SKColorType.Rgba8888 ) : CutWeapon( pic );
				using ( cut )
					cutouts.Add( (f, Video.CutInRenderer.Trim( cut )) );
			}

			// 3. Place, shadow, tint.
			var w = background.Width;
			var h = background.Height;
			var current = background.Copy( SKColorType.Rgba8888 );
			using var allMask = new SKBitmap( new SKImageInfo( w, h, SKColorType.Gray8, SKAlphaType.Opaque ) );
			var masks = new List<SKBitmap>();
			var placements = new List<(string Name, SKBitmap Cut, SKMatrix Matrix)>();
			try
			{
				foreach ( var (f, cut) in cutouts )
				{
					var scale = (float)(h * Math.Clamp( f.Height, 0.05, 1.5 ) / cut.Height);
					var feet = new SKPoint( (float)(w * f.X), (float)(h * f.Y) );
					var m = SKMatrix.CreateScale( f.Flip ? -scale : scale, scale );
					m = m.PostConcat( SKMatrix.CreateTranslation( feet.X - (f.Flip ? -1 : 1) * cut.Width * scale / 2, feet.Y - cut.Height * scale ) );
					if ( r.Shadows )
						DrawContactShadow( current, feet, cut.Width * scale * 0.55f );
					placements.Add( (Characters.Find( f.Character )?.Name ?? f.Character, cut, m) );
					var (placed, mask) = WeaponStamp.Place( current, cut, m, r.LightMatch );
					current.Dispose();
					current = placed;
					masks.Add( mask );
				}
				var composed = Library.Add( new ArtRecord
				{
					Kind = "compose",
					Parent = backgroundId,
					By = r.By,
					Description = string.Join( "; ", r.Figures.Select( f => $"{f.Character}: {f.Description}" ) ),
					Mastery = r.Mastery,
					Characters = r.Figures.Select( f => Characters.Find( f.Character )?.Name ?? f.Character ).Distinct().ToList(),
					Note = "composed one by one",
				}, current );
				SaveLayers( composed, background, placements );

				// 4. Blend only the outlines (each figure's thin band), never inside a figure.
				var last = composed;
				if ( r.BlendEdges )
				{
					var inputs = Path.Combine( Home.Inputs, ArtLibrary.NewId() + "-edges" );
					Directory.CreateDirectory( inputs );
					// Online, every outline goes in one picture to Google (one call); on this PC, one figure at a time.
					var seams = online ? new List<SKBitmap> { MergeMasks( masks ) } : masks;
					for ( var i = 0; i < seams.Count; i++ )
					{
						using var seam = WeaponStamp.Seam( seams[i], 5, 1 );
						var file = Path.Combine( inputs, $"seam{i}.png" );
						Pictures.SavePng( seam, file );
						progress?.Report( new EngineProgress { Stage = online ? "Blending everyone into the scene" : $"Blending {cutouts[i].Figure.Character} into the scene", Overall = -1 } );
						var fixedUp = await Fix( new FixRequest
						{
							Image = last.Id,
							MaskFile = file,
							Description = "soft rim light and shadow where the figure meets the scene",
							Mastery = r.Mastery,
							Characters = new(),
							Strength = 0.3,
							Count = 1,
							UseReferences = false,
							Padding = 16,
							Draft = r.Draft,
							By = r.By,
						}, progress, cancel );
						if ( fixedUp.Records.Count > 0 )
							last = fixedUp.Records[0];
					}
					if ( online )
						seams[0].Dispose();
					// Put every figure's exact pixels back on top (the band repaint never changes them).
					using var blended = Pictures.Load( Library.PngPath( last ) );
					var exact = blended.Copy( SKColorType.Rgba8888 );
					foreach ( var mask in masks )
					{
						using var withFigure = KeepInside( exact, current, mask );
						exact.Dispose();
						exact = withFigure.Copy();
					}
					using ( exact )
						Pictures.SavePng( exact, Library.PngPath( last ) );
					last.Kind = "compose";
					last.Note = "composed one by one, edges blended";
					Library.Save( last );
				}
				result.Records.Add( last );
				var finish = !r.Draft && (r.Finish ?? false);
				if ( finish )
				{
					var q = Quality();
					// A gentle finish: detail without redrawing faces.
					q.DetailStrength = Math.Min( q.DetailStrength, 0.25 );
					var plan = new JobPlan( progress, FinishWork( q, w, h ) );
					var cast = r.Figures.Select( f => Characters.Find( f.Character ) ).Where( c => c is not null ).ToList();
					var loras = new GenerateJob();
					result.Records.Add( await Enhance( last, last.Prompt ?? "", last.NegativePrompt ?? "", q, q.Scale, loras.Loras, r.By, plan, "", cancel, result ) );
				}
			}
			finally
			{
				current.Dispose();
				foreach ( var m in masks )
					m.Dispose();
			}
		}
		finally
		{
			foreach ( var (_, cut) in cutouts )
				cut.Dispose();
		}
		result.Took = DateTime.UtcNow - started;
		return result;
	}

	static void DrawContactShadow( SKBitmap picture, SKPoint feet, float width )
	{
		using var canvas = new SKCanvas( picture );
		using var paint = new SKPaint
		{
			IsAntialias = true,
			Color = new SKColor( 0, 0, 0, 110 ),
			MaskFilter = SKMaskFilter.CreateBlur( SKBlurStyle.Normal, Math.Max( 4, width * 0.12f ) ),
		};
		canvas.DrawOval( feet.X, feet.Y - width * 0.02f, width / 2, width * 0.08f, paint );
	}

	/// <summary>The weapon reference: ref:N / file / library id, else the sheet's full-weapon close-up.</summary>
	string WeaponReference( CharacterSheet sheet, string reference )
	{
		if ( !string.IsNullOrWhiteSpace( reference ) )
		{
			var m = System.Text.RegularExpressions.Regex.Match( reference.Trim(), @"^ref:(?:[^/]+/)?(\d+)$" );
			if ( m.Success )
			{
				var n = int.Parse( m.Groups[1].Value );
				if ( n < 1 || n > sheet.Refs.Count )
					throw new ArgumentException( $"{sheet.Name} has no reference {n}." );
				return Characters.RefPath( sheet, sheet.Refs[n - 1] );
			}
			return Library.Resolve( reference ) ?? throw new FileNotFoundException( $"No picture called {reference}." );
		}
		static int Score( string shows )
		{
			var t = (shows ?? "").ToLowerInvariant();
			var weapon = t.Contains( "sword" ) || t.Contains( "blade" ) || t.Contains( "weapon" ) || t.Contains( "spear" ) || t.Contains( "axe" ) || t.Contains( "staff" );
			if ( !weapon || t.Contains( "hilt" ) && !t.Contains( "full" ) ) return weapon ? 1 : 0;
			return t.Contains( "full" ) ? 3 : 2;
		}
		var best = sheet.Refs.Select( x => (Ref: x, Score: Score( x.Shows )) ).Where( x => x.Score > 0 && File.Exists( Characters.RefPath( sheet, x.Ref ) ) )
			.OrderByDescending( x => x.Score ).FirstOrDefault();
		if ( best.Ref is null )
			throw new InvalidOperationException( $"{sheet.Name} has no weapon reference yet. Add one with shows like \"her sword up close, full blade\"." );
		return Characters.RefPath( sheet, best.Ref );
	}

	SKBitmap CutWeapon( SKBitmap weapon )
	{
		if ( !ModelCatalog.IsInstalled( Home, ModelCatalog.Cutout ) )
			throw new InvalidOperationException( "The Background remover isn't installed yet (Setup tab); it cuts the weapon out of its reference." );
		using var cut = BackgroundRemover.Remove( weapon, ModelCatalog.PathOf( Home, ModelCatalog.Cutout ) );
		return cut.Copy( SKColorType.Rgba8888 );
	}

	/// <summary>Inside the mask, the exact weapon pixels; outside, the blended picture.</summary>
	static SKBitmap KeepInside( SKBitmap blended, SKBitmap exact, SKBitmap mask )
	{
		using var b = blended.Width == exact.Width && blended.Height == exact.Height ? blended.Copy( SKColorType.Rgba8888 ) : Pictures.Resize( blended, exact.Width, exact.Height );
		var result = b.Copy( SKColorType.Rgba8888 );
		using var e = exact.Copy( SKColorType.Rgba8888 );
		var rp = result.GetPixelSpan().ToArray();
		var ep = e.GetPixelSpan();
		var mp = mask.GetPixelSpan();
		for ( var i = 0; i < mp.Length; i++ )
		{
			// Fully covered weapon pixels stay exact; the soft outline belongs to the seam blend.
			if ( mp[i] < 250 )
				continue;
			for ( var c = 0; c < 3; c++ )
				rp[i * 4 + c] = ep[i * 4 + c];
		}
		WeaponStamp.Write( result, rp );
		return result;
	}

	/// <summary>
	/// Draws the character's design sheet (house format: views, portrait, eye, parts with notes, weapon, palette)
	/// from their reference pictures and saves it to the library as a "design-sheet" picture. CPU, about a second.
	/// </summary>
	public ArtRecord MakeDesignSheet( string character, string by = "Niduus" )
	{
		var sheet = Characters.Find( character ) ?? throw new ArgumentException( $"No character sheet for \"{character}\"." );
		var started = DateTime.Now;
		using var picture = DesignSheet.Render( sheet, Characters, TitleFont() );
		return Library.Add( new ArtRecord
		{
			Kind = "design-sheet",
			By = by,
			Description = $"{sheet.Name}: design sheet",
			Mastery = sheet.Mastery,
			Characters = new List<string> { sheet.Name },
			Width = picture.Width,
			Height = picture.Height,
			Seconds = (DateTime.Now - started).TotalSeconds,
			Note = sheet.Status,
		}, picture );
	}

	// ---------------------------------------------------------------- character sheet pictures

	/// <summary>
	/// Paints sheet views of one character on a plain background at first-picture size, without finishing or
	/// corner clean-up, so a view takes about a minute. Keep the good ones as references (Characters).
	/// </summary>
	public async Task<StudioResult> MakeSheet( SheetRequest r, IProgress<EngineProgress> progress, CancellationToken cancel )
	{
		var result = new StudioResult();
		var sheet = Characters.Find( r.Character ) ?? throw new ArgumentException( $"No character sheet for \"{r.Character}\"." );
		var views = r.Views.Select( SheetViews.Get ).Where( v => v is not null ).Distinct().ToList();
		if ( views.Count == 0 )
			throw new ArgumentException( "Pick at least one view: " + string.Join( ", ", SheetViews.All.Select( v => v.Id ) ) );
		if ( NanoBanana.Active( Home ) )
			return await SheetNano( r, sheet, views, result, progress, cancel );
		var q = Quality();
		var count = Math.Clamp( r.Count, 1, 4 );
		var draft = r.Draft && ModelCatalog.IsInstalled( Home, ModelCatalog.Lcm );
		if ( r.Draft && !draft )
			result.Warnings.Add( "Rough drafts need the Fast drafts (LCM) download; painted normally." );
		var steps = draft ? 6 : q.Steps;
		var clean = q.CleanCorners;
		var plan = new JobPlan( progress, views.Sum( v => { var (vw, vh) = q.SizeFor( v.Shape ); return JobPlan.Work( vw, vh, steps ) * count; } )
			+ (clean ? views.Count * count * CornerWork( q ) : 0) );
		var seed = r.Seed ?? Random.Shared.NextInt64( 1, int.MaxValue );
		var started = DateTime.UtcNow;
		using var art = r.FromCardArt ? await Task.Run( () => SheetSource( sheet, result ), cancel ) : null;
		for ( var i = 0; i < views.Count; i++ )
		{
			var view = views[i];
			var scene = $"{sheet.Name}, {view.Words}, {SheetViews.Backdrop}" + (string.IsNullOrWhiteSpace( r.Extra ) ? "" : ", " + r.Extra.Trim());
			// Body views are a turnaround: no weapon (it has its own view), and the design-sheet picture of the same
			// view (when there is one) is the reference, not the card art's action pose.
			var viewSheet = SheetViews.ForView( sheet, view.Id, out var viewRef );
			// No Mastery mood and no house style on sheets: the character's own colours on a plain backdrop matter
			// here (Masterless's black-and-white mood turned Yharon's opal scales grey; the house style's smoke,
			// mist and "avoid plain background" painted scenery into turnarounds).
			var built = PromptBuilder.Build( scene, "None", new[] { viewSheet }, StyleRules.Load( Home ), houseStyle: false );
			built = built with { Positive = built.Positive + ", " + SheetViews.Style };
			var shape = art is not null && view.Shape == "portrait" && art.Width > art.Height * 1.2 ? "wide" : view.Shape;
			var (w, h) = q.SizeFor( shape );
			var job = new GenerateJob
			{
				Prompt = built.Positive,
				NegativePrompt = Join( built.Negative, SheetViews.Avoid ),
				Width = w,
				Height = h,
				Draft = draft,
				Steps = steps,
				Cfg = draft ? 1.5 : q.Cfg,
				Sampler = q.Sampler,
				Scheduler = q.Scheduler,
				Attention = q.Attention,
				Seeds = Seeds( seed + i * 10, count ),
			};
			// Sheets should look like the card art, so the references pull harder than in scenes.
			AddReferences( job, new List<CharacterSheet> { viewSheet }, r.UseReferences, Math.Max( sheet.RefStrength, 0.85 ), null, result );
			AddLoras( job, new List<CharacterSheet> { sheet } );
			// Body views: a standing stick figure fixes the anatomy (two arms, two legs, whole body, facing the
			// right way). The card art's action pose is not used as a start for them (it carried scythes, rain and
			// lost legs into turnarounds).
			var body = SheetViews.IsBody( view.Id );
			if ( body && ModelCatalog.IsInstalled( Home, ModelCatalog.ControlPose ) )
			{
				using var pose = Drawings.Pose( w, h, new[] { Drawings.Standing( w * 0.2, w * 0.8, h, view.Id ) } );
				job.Guide = GuideKind.Pose;
				job.GuideImage = SaveInput( pose, $"sheet-{sheet.Id}-{view.Id}-pose" );
				job.GuideStrength = 0.9;
			}
			else if ( body )
				result.Warnings.Add( "Body views are steadier with the Pose guide download (Setup tab)." );
			if ( art is not null && viewRef is null && !body )
			{
				var (crop, strength, outline) = SheetStart( view.Id );
				using var start = SheetCanvas( art, crop, w, h, view.Id == "face" );
				job.InitImage = SaveInput( start, $"sheet-{sheet.Id}-{view.Id}" );
				job.Strength = draft ? Math.Min( 0.9, strength + 0.1 ) : strength;
				if ( outline > 0 && ModelCatalog.IsInstalled( Home, ModelCatalog.ControlCanny ) )
				{
					job.Guide = GuideKind.Canny;
					job.GuideImage = job.InitImage;
					job.GuideStrength = outline;
				}
			}
			var before = result.Records.Count;
			var stage = plan.Stage( $"Sheet: {view.Name}" + (views.Count > 1 ? $" ({i + 1} of {views.Count})" : ""), JobPlan.Work( w, h, steps ) * count );
			await Run( job, result, stage, cancel, ( file, s2 ) => new ArtRecord
			{
				Kind = "sheet",
				By = r.By,
				Description = $"{sheet.Name}: {view.Name}" + (string.IsNullOrWhiteSpace( r.Extra ) ? "" : $" ({r.Extra.Trim()})"),
				Mastery = sheet.Mastery,
				Note = view.Id,
			}, keepCharacters: new List<string> { sheet.Name } );
			if ( clean )
				for ( var n = before; n < result.Records.Count; n++ )
					await CleanCorners( result.Records[n], "None", plan, $" ({view.Name})", cancel, result, draft );
		}
		await ScrubAll( result, progress, cancel );
		result.Took = DateTime.UtcNow - started;
		return result;
	}

	/// <summary>Keeps a library picture as one of a character's references.</summary>
	public CharacterRef KeepAsReference( string image, string character, string shows = null )
	{
		var sheet = Characters.Find( character ) ?? throw new ArgumentException( $"No character sheet for \"{character}\"." );
		var record = Library.Get( image );
		var path = Library.Resolve( image );
		var view = record is not null ? SheetViews.Get( record.Note ?? "" ) : null;
		return Characters.AddRef( sheet, path, null, shows ?? view?.Name ?? record?.Description ?? Path.GetFileNameWithoutExtension( path ) );
	}

	// ---------------------------------------------------------------- planning (for the live tracker)

	static double CornerWork( QualitySettings q ) => JobPlan.Work( 768, 528, q.Steps * 0.85 );

	static double FinishWork( QualitySettings q, int w, int h )
	{
		var tw = (int)Math.Round( w * q.Scale / 8 ) * 8;
		var th = (int)Math.Round( h * q.Scale / 8 ) * 8;
		var boxes = Tiles.Boxes( tw, th, q.TileSize, q.TileOverlap );
		var work = q.Upscaler == "esrgan" && q.Scale > 1.01 ? JobPlan.Work( w, h, q.Steps ) * 0.4 : 0;
		for ( var pass = 0; pass < q.DetailPasses; pass++ )
			work += boxes.Count * JobPlan.Work( boxes[0].Width, boxes[0].Height, q.DetailSteps * (pass == 0 ? q.DetailStrength : q.DetailStrength * 0.7) ) * (q.TileGuide ? 1.3 : 1.0);
		return work;
	}

	// ---------------------------------------------------------------- corner clean-up

	/// <summary>
	/// Repaints the two bottom corners with plain background, where SD 1.5 likes to invent signatures and
	/// watermarks. The picture file is updated in place (it is the first picture, before finishing).
	/// </summary>
	async Task CleanCorners( ArtRecord record, string mastery, JobPlan plan, string label, CancellationToken cancel, StudioResult result, bool draft = false )
	{
		if ( !Limits.IsOn( "text" ) )
			return;
		// Both bottom corners in one engine run over the whole picture (the model sees the scene, so the repaint
		// blends in), only the corner boxes kept from it. SD 1.5 invents signatures there, in drafts too.
		var path = Library.PngPath( record );
		var q = Quality();
		using var source = Pictures.Load( path );
		var cw = (int)(source.Width * 0.30);
		var ch = (int)(source.Height * 0.16);
		var corners = new[]
		{
			new Shape { Kind = "rect", Points = new() { 0, source.Height - ch, cw, ch } },
			new Shape { Kind = "rect", Points = new() { source.Width - cw, source.Height - ch, cw, ch } },
		};
		var style = MasteryStyles.Get( string.IsNullOrWhiteSpace( mastery ) ? record.Mastery : mastery );
		var prompt = "seamless continuation of the surrounding background scenery, clean empty corners, " + (style.Words.Length > 0 ? style.Words + ", " : "") + MasteryStyles.House;
		var folder = Path.Combine( Home.Jobs, ArtLibrary.NewId() + "-corners" );
		using var mask = Drawings.Mask( source.Width, source.Height, corners );
		var w = (int)Math.Round( source.Width / 8.0 ) * 8;
		var h = (int)Math.Round( source.Height / 8.0 ) * 8;
		using ( var sized = Pictures.Resize( source, w, h ) )
			Pictures.SavePng( sized, Path.Combine( folder, "in", "picture.png" ) );
		using ( var sizedMask = Pictures.Resize( mask, w, h ) )
			Pictures.SavePng( sizedMask, Path.Combine( folder, "in", "mask.png" ) );
		var lcm = draft && ModelCatalog.IsInstalled( Home, ModelCatalog.Lcm );
		var job = new GenerateJob
		{
			Prompt = prompt,
			NegativePrompt = MasteryStyles.HouseAvoid,
			Width = w,
			Height = h,
			Draft = lcm,
			Steps = lcm ? 6 : q.Steps,
			Cfg = lcm ? 1.5 : q.Cfg,
			Sampler = q.Sampler,
			Scheduler = q.Scheduler,
			Attention = q.Attention,
			Seeds = new() { (record.Seed + 7) % int.MaxValue },
			InitImage = Path.Combine( folder, "in", "picture.png" ),
			MaskImage = Path.Combine( folder, "in", "mask.png" ),
			Strength = 0.85,
		};
		var stage = plan?.Stage( "Removing signatures" + label, CornerWork( q ) ) ?? new Progress<EngineProgress>();
		var run = await EngineRunner.Run( Home, job, Path.Combine( folder, "out" ), stage, cancel );
		if ( run.Images.Count == 0 )
		{
			result.Warnings.Add( "Signature clean-up skipped (the engine stopped)." );
			return;
		}
		using var painted = Pictures.Load( run.Images[0] );
		using var back = Pictures.Resize( painted, source.Width, source.Height );
		using var blended = Pictures.KeepOutsideMask( source, back, mask, 10 );
		Pictures.SavePng( blended, path );
		record.Note = string.IsNullOrWhiteSpace( record.Note ) ? "corners cleaned" : record.Note + "; corners cleaned";
		Library.Save( record );
	}

	// ---------------------------------------------------------------- text / signature removal

	/// <summary>Finds and paints out any text (signatures, "branding", logos, letters) in every picture of a result.</summary>
	/// <summary>
	/// Finds the face in each picture of one character and repaints it from their portrait reference (face words,
	/// face locks and portrait only), so the face stays 1:1 whatever the rest of the prompt pulled it toward.
	/// Group scenes, drafts and characters without a face/portrait reference are left alone.
	/// </summary>
	/// <summary>The character's canonical face picture (a ref whose "shows" says canonical face or face from card art).</summary>
	SKBitmap CanonicalFace( CharacterSheet sheet )
	{
		var r = sheet.Refs.FirstOrDefault( x => Regex.IsMatch( x.Shows ?? "", @"canonical face|face from (the )?card art", RegexOptions.IgnoreCase ) && File.Exists( Characters.RefPath( sheet, x ) ) );
		return r is null ? null : Pictures.Load( Characters.RefPath( sheet, r ) );
	}

	async Task FaceAll( StudioResult result, List<CharacterSheet> cast, bool draft, IProgress<EngineProgress> progress, CancellationToken cancel, string by )
	{
		if ( draft || cast.Count != 1 || !Quality().FaceFix )
			return;
		var sheet = cast[0];
		if ( !sheet.Refs.Any( r => Regex.IsMatch( r.Shows ?? "", @"\b(face|portrait)\b", RegexOptions.IgnoreCase ) ) )
			return; // (a canonical face ref says "face" too)
		if ( !ModelCatalog.IsInstalled( Home, ModelCatalog.FaceDetect ) )
		{
			try
			{
				progress?.Report( new EngineProgress { Stage = "Getting the face finder (12 MB, once)", Overall = -1 } );
				await ModelCatalog.Download( Home, ModelCatalog.Get( ModelCatalog.FaceDetect ), null, cancel );
			}
			catch ( Exception e ) when ( e is not OperationCanceledException )
			{
				result.Warnings.Add( "Face repaint skipped: the face finder couldn't be downloaded (Setup tab). " + e.Message );
				return;
			}
		}
		var model = ModelCatalog.PathOf( Home, ModelCatalog.FaceDetect );
		// Their canonical face (a crop of the card art's face) and its landmarks, for the 1:1 stamp.
		using var stampRef = CanonicalFace( sheet );
		var stampFace = stampRef is null ? default : await Task.Run( () => FaceFinder.Find( stampRef, model, 0.8f ).OrderByDescending( f => f.Box.Width * f.Box.Height ).FirstOrDefault(), cancel );
		var records = result.Records.ToList();
		for ( var i = 0; i < records.Count; i++ )
		{
			var record = records[i];
			var path = Library.PngPath( record );
			if ( !File.Exists( path ) )
				continue;
			List<FoundFace> faces;
			int pw, ph;
			using ( var picture = Pictures.Load( path ) )
			{
				pw = picture.Width;
				ph = picture.Height;
				faces = await Task.Run( () => FaceFinder.Find( picture, model, 0.85f ), cancel );
			}
			// The character's face: the biggest one found, if it is big enough to repaint well.
			var face = faces.OrderByDescending( f => f.Box.Width * f.Box.Height ).FirstOrDefault();
			if ( faces.Count == 0 || face.Box.Height < Math.Min( pw, ph ) * 0.04 )
				continue;
			// Best: their real face from the card art, put in 1:1 (when the head looks the same way).
			if ( stampRef is not null && FaceStamp.Fits( face, stampFace ) )
			{
				progress?.Report( new EngineProgress { Stage = $"Putting {sheet.Name}'s card-art face in", Overall = 0.97 } );
				SKBitmap stamped;
				using ( var picture = Pictures.Load( path ) )
				using ( var put = FaceStamp.Stamp( picture, face, stampRef, stampFace ) )
					// Shaded like the painting: the scene's light and shadow over her exact features.
					stamped = FaceStamp.Relight( picture, put, Math.Max( 4, face.EyeDistance * 0.18f ) );
				using ( stamped )
				{
					var rec = Library.Add( new ArtRecord
					{
						Kind = "face",
						Parent = record.Id,
						By = by,
						Description = record.Description,
						Mastery = record.Mastery,
						Characters = record.Characters.ToList(),
						Prompt = record.Prompt,
						NegativePrompt = record.NegativePrompt,
						Seed = record.Seed,
						Note = $"{sheet.Name}'s face from the card art, put in 1:1",
					}, stamped );
					var final = rec;
					// A light painting pass over the head redraws the stamped face in the picture's own brushwork and
					// light, so it doesn't look pasted on; at 0.3 the features stay the card art's.
					var b2 = face.Box;
					var blend = await Fix( new FixRequest
					{
						Image = rec.Id,
						Area = new() { new Shape { Kind = "ellipse", Points = new() { b2.X + b2.Width / 2.0, b2.Y + b2.Height * 0.5, b2.Width * 0.85, b2.Height * 0.85 } } },
						Description = $"{sheet.Name}'s face exactly as on their portrait, painted brushwork matching the illustration",
						Characters = new() { sheet.Name },
						Strength = 0.3,
						Count = 1,
						Seed = record.Seed + 11,
						ReferenceStrength = 0.8,
						Padding = Math.Max( 48, b2.Width / 2 ),
						By = by,
					}, null, cancel );
					if ( blend.Records.Count > 0 )
					{
						final = blend.Records[0];
						final.Kind = "face";
						final.Note = $"{sheet.Name}'s face from the card art, shaded and painted into the picture";
						Library.Save( final );
					}
					var at = result.Records.IndexOf( record );
					if ( at >= 0 )
						result.Records[at] = final;
					result.Warnings.Add( $"{sheet.Name}'s face put in from the card art and painted into the picture (before: {record.Id})." );
				}
				continue;
			}
			var b = face.Box;
			progress?.Report( new EngineProgress { Stage = $"Repainting {sheet.Name}'s face from the portrait" + (records.Count > 1 ? $" ({i + 1} of {records.Count})" : ""), Overall = 0.97 } );
			var fixedUp = await Fix( new FixRequest
			{
				Image = record.Id,
				// The face plus its hairline and chin, as an ellipse so the blend follows the head.
				Area = new() { new Shape { Kind = "ellipse", Points = new() { b.X + b.Width / 2.0, b.Y + b.Height * 0.45, b.Width * 0.62, b.Height * 0.68 } } },
				Description = $"{sheet.Name}'s face exactly as on their portrait",
				Characters = new() { sheet.Name },
				Strength = 0.5,
				Count = 1,
				Seed = record.Seed + 7,
				ReferenceStrength = 0.85,
				Padding = Math.Max( 32, b.Width / 2 ),
				By = by,
			}, null, cancel );
			result.Warnings.AddRange( fixedUp.Warnings.Where( w => !w.StartsWith( "Face repaint:" ) ) );
			if ( fixedUp.Records.Count > 0 )
			{
				var idx = result.Records.IndexOf( record );
				if ( idx >= 0 )
					result.Records[idx] = fixedUp.Records[0];
				result.Warnings.Add( $"{sheet.Name}'s face repainted from the portrait (before: {record.Id})." );
			}
		}
	}

	async Task ScrubAll( StudioResult result, IProgress<EngineProgress> progress, CancellationToken cancel )
	{
		foreach ( var record in result.Records.ToList() )
			await ScrubText( record, progress, cancel, result );
	}

	/// <summary>
	/// Reads the whole picture with the text finder (in full-size pieces, so small signatures aren't missed),
	/// repaints each patch of writing with the surrounding scenery, then reads it again; up to three rounds.
	/// The picture is changed in place. Returns how many patches were painted out.
	/// </summary>
	public async Task<int> ScrubText( ArtRecord record, IProgress<EngineProgress> progress, CancellationToken cancel, StudioResult result = null )
	{
		ArtSettings.Load( Home );
		if ( !Limits.IsOn( "text" ) )
			return 0;
		var model = ModelCatalog.PathOf( Home, ModelCatalog.TextDetect );
		if ( !ModelCatalog.IsInstalled( Home, ModelCatalog.TextDetect ) )
		{
			try
			{
				progress?.Report( new EngineProgress { Stage = "Getting the text finder (5 MB, once)", Overall = -1 } );
				await ModelCatalog.Download( Home, ModelCatalog.Get( ModelCatalog.TextDetect ), null, cancel );
			}
			catch ( Exception e ) when ( e is not OperationCanceledException )
			{
				result?.Warnings.Add( "Text clean-up skipped: the text finder couldn't be downloaded (Setup tab). " + e.Message );
				return 0;
			}
		}
		var path = Library.PngPath( record );
		if ( !File.Exists( path ) )
			return 0;
		var removed = 0;
		for ( var round = 0; round < 3; round++ )
		{
			using var picture = Pictures.Load( path );
			var found = await Task.Run( () => TextDetector.Find( picture, model ), cancel );
			if ( found.Count == 0 )
				break;
			var groups = TextDetector.Groups( found, 48, 420 );
			var style = MasteryStyles.Get( record.Mastery );
			var prompt = "seamless continuation of the surrounding scenery and texture, nothing written, " + (style.Words.Length > 0 ? style.Words + ", " : "") + MasteryStyles.House;
			var negative = "(text, letters, words, writing, signature, watermark, logo, branding, username, calligraphy:1.5), " + MasteryStyles.HouseAvoid;
			SKBitmap current = picture.Copy();
			try
			{
				for ( var g = 0; g < groups.Count; g++ )
				{
					progress?.Report( new EngineProgress { Stage = $"Removing text ({g + 1} of {groups.Count})", Overall = -1 } );
					var area = Grow( groups[g], 6 ).Clamp( current.Width, current.Height );
					var painted = await RepaintArea( current, area, prompt, negative, round == 0 ? 0.9 : 1.0, record.Seed + 31 * (round + 1) + g, null, cancel );
					if ( painted is null )
						continue;
					current.Dispose();
					current = painted;
					removed++;
				}
				Pictures.SavePng( current, path );
			}
			finally
			{
				current.Dispose();
			}
		}
		if ( removed > 0 )
		{
			record.Note = string.IsNullOrWhiteSpace( record.Note ) ? $"text removed ({removed})" : record.Note + $"; text removed ({removed})";
			Library.Save( record );
		}
		return removed;
	}

	static Box Grow( Box b, int by ) => new( b.X - by, b.Y - by, b.Width + by * 2, b.Height + by * 2 );

	/// <summary>Repaints one box of a picture (soft edges) at about 640 px and returns the whole picture, or null.</summary>
	async Task<SKBitmap> RepaintArea( SKBitmap source, Box area, string prompt, string negative, double strength, long seed, IProgress<EngineProgress> progress, CancellationToken cancel )
	{
		var q = Quality();
		using var mask = Drawings.Mask( source.Width, source.Height, new[] { new Shape { Kind = "rect", Points = new() { area.X, area.Y, area.Width, area.Height } } } );
		const int pad = 48;
		var box = new Box( area.X - pad, area.Y - pad, area.Width + pad * 2, area.Height + pad * 2 ).Clamp( source.Width, source.Height );
		var scale = 640.0 / Math.Max( box.Width, box.Height );
		var pw = Math.Max( 256, (int)Math.Round( box.Width * scale / 8 ) * 8 );
		var ph = Math.Max( 256, (int)Math.Round( box.Height * scale / 8 ) * 8 );
		var folder = Path.Combine( Home.Jobs, ArtLibrary.NewId() + "-area" );
		using var cropOriginal = Pictures.Crop( source, box );
		using var cropMask = Pictures.Crop( mask, box );
		using ( var big = Pictures.Resize( cropOriginal, pw, ph ) )
			Pictures.SavePng( big, Path.Combine( folder, "in", "area.png" ) );
		using ( var bigMask = Pictures.Resize( cropMask, pw, ph ) )
			Pictures.SavePng( bigMask, Path.Combine( folder, "in", "area-mask.png" ) );
		var job = new GenerateJob
		{
			Prompt = prompt,
			NegativePrompt = negative,
			Width = pw,
			Height = ph,
			Steps = q.Steps,
			Cfg = q.Cfg,
			Sampler = q.Sampler,
			Scheduler = q.Scheduler,
			Attention = q.Attention,
			Seeds = new() { seed % int.MaxValue },
			InitImage = Path.Combine( folder, "in", "area.png" ),
			MaskImage = Path.Combine( folder, "in", "area-mask.png" ),
			Strength = strength,
		};
		var run = await EngineRunner.Run( Home, job, Path.Combine( folder, "out" ), progress, cancel );
		if ( run.Images.Count == 0 )
			return null;
		using var painted = Pictures.Load( run.Images[0] );
		using var back = Pictures.Resize( painted, box.Width, box.Height );
		using var blended = Pictures.KeepOutsideMask( cropOriginal, back, cropMask, 8 );
		var whole = source.Copy();
		using ( var canvas = new SKCanvas( whole ) )
			canvas.DrawBitmap( blended, box.X, box.Y );
		return whole;
	}

	/// <summary>The quality settings in use (Settings tab), kept in safe ranges.</summary>
	public QualitySettings Quality() => (ArtSettings.Load( Home ).Quality ?? QualitySettings.Preset( QualitySettings.HighDetail )).Clamped();

	// ---------------------------------------------------------------- finishing

	/// <summary>
	/// Enlarges a picture (ESRGAN when installed) and repaints it tile by tile for detail, DetailPasses times.
	/// Tiles keep each engine run small enough for an 8 GB card at any final size.
	/// </summary>
	public async Task<ArtRecord> Enhance( ArtRecord parent, string prompt, string negative, QualitySettings q, double scale, List<LoraUse> loras,
		string by, JobPlan plan, string label, CancellationToken cancel, StudioResult result )
	{
		q = q.Clamped();
		var started = DateTime.UtcNow;
		var sourcePath = Library.PngPath( parent );
		using var source = Pictures.Load( sourcePath );
		scale = Math.Clamp( scale, 1.0, 4.0 );
		var tw = Math.Max( 8, (int)Math.Round( source.Width * scale / 8 ) * 8 );
		var th = Math.Max( 8, (int)Math.Round( source.Height * scale / 8 ) * 8 );
		var folder = Path.Combine( Home.Jobs, ArtLibrary.NewId() + "-finish" );
		Directory.CreateDirectory( folder );

		SKBitmap current = null;
		try
		{
			if ( scale > 1.01 && q.Upscaler == "esrgan" )
			{
				if ( ModelCatalog.IsInstalled( Home, ModelCatalog.Esrgan ) )
				{
					var upFolder = Path.Combine( folder, "enlarge" );
					var run = await EngineRunner.RunScript( Home, DglWriter.WriteUpscale( sourcePath, Path.Combine( upFolder, "%03d.png" ), Home ), upFolder, 1,
						plan.Stage( "Enlarging" + label, JobPlan.Work( source.Width, source.Height, q.Steps ) * 0.4 ), cancel );
					if ( run.Images.Count > 0 )
					{
						using var big = Pictures.Load( run.Images[0] );
						current = Pictures.Resize( big, tw, th );
					}
					else
						result.Warnings.Add( "The sharp enlarger failed, so a plain resize was used:" + Environment.NewLine + EngineRunner.Tail( run.Log, 6 ) );
				}
				else
					result.Warnings.Add( "Sharp enlarger (Real-ESRGAN) not installed; used a plain resize (Setup tab)." );
			}
			current ??= Pictures.Resize( source, tw, th );

			var guide = q.TileGuide && ModelCatalog.IsInstalled( Home, ModelCatalog.ControlTile );
			if ( q.TileGuide && !guide )
				result.Warnings.Add( "Detail guide (ControlNet Tile) not installed; detail passes ran without it (Setup tab)." );
			for ( var pass = 0; pass < q.DetailPasses; pass++ )
			{
				var boxes = Tiles.Boxes( tw, th, q.TileSize, q.TileOverlap );
				var passFolder = Path.Combine( folder, $"pass{pass + 1}" );
				var inputs = new List<string>();
				for ( var i = 0; i < boxes.Count; i++ )
				{
					using var tile = Pictures.Crop( current, boxes[i] );
					var path = Path.Combine( passFolder, "in", $"tile{i:000}.png" );
					Pictures.SavePng( tile, path );
					inputs.Add( path );
				}
				var job = new GenerateJob
				{
					Prompt = prompt,
					NegativePrompt = negative,
					Width = boxes[0].Width,
					Height = boxes[0].Height,
					Steps = q.DetailSteps,
					Cfg = q.Cfg,
					Sampler = q.Sampler,
					Scheduler = q.Scheduler,
					Attention = q.Attention,
					Seeds = new() { (parent.Seed + pass + 1) % int.MaxValue },
					// Later passes refine more gently.
					Strength = pass == 0 ? q.DetailStrength : q.DetailStrength * 0.7,
					TileInputs = inputs,
					TileGuide = guide,
					TileGuideStrength = q.TileGuideStrength,
				};
				job.Loras.AddRange( loras ?? new() );
				var stageName = (q.DetailPasses > 1 ? $"Adding detail, pass {pass + 1} of {q.DetailPasses}" : "Adding detail") + label;
				var weight = boxes.Count * JobPlan.Work( boxes[0].Width, boxes[0].Height, q.DetailSteps * job.Strength ) * (guide ? 1.3 : 1.0);
				var run = await EngineRunner.Run( Home, job, Path.Combine( passFolder, "out" ), plan.Stage( stageName, weight ), cancel );
				if ( run.Images.Count != boxes.Count )
					throw new InvalidOperationException( "The detail pass stopped early:" + Environment.NewLine + EngineRunner.Tail( run.Log, 15 ) );
				var painted = run.Images.Select( Pictures.Load ).ToList();
				try
				{
					var blended = Tiles.Blend( current, boxes, painted, q.TileOverlap );
					current.Dispose();
					current = blended;
				}
				finally
				{
					foreach ( var p in painted )
						p.Dispose();
				}
			}

			if ( q.Pop > 0 )
			{
				var graded = Polish.Apply( current, q.Pop );
				current.Dispose();
				current = graded;
			}

			var record = new ArtRecord
			{
				Kind = "finish",
				Parent = parent.Id,
				By = by,
				Description = parent.Description,
				Mastery = parent.Mastery,
				Characters = parent.Characters.ToList(),
				Prompt = prompt,
				NegativePrompt = negative,
				Seed = parent.Seed,
				Steps = q.DetailSteps,
				Cfg = q.Cfg,
				Strength = q.DetailPasses > 0 ? q.DetailStrength : 0,
				Guide = guide && q.DetailPasses > 0 ? "Tile" : "",
				Note = $"{q.Name}: x{scale:0.##}, {q.DetailPasses} detail pass(es){(q.Pop > 0 ? $", pop {q.Pop:0.#}" : "")}",
				Seconds = Math.Round( (DateTime.UtcNow - started).TotalSeconds, 1 ),
			};
			var added = Library.Add( record, current );
			await ScrubText( added, null, cancel, result );
			return added;
		}
		finally
		{
			current?.Dispose();
		}
	}

	// ---------------------------------------------------------------- fix an area

	public async Task<StudioResult> Fix( FixRequest r, IProgress<EngineProgress> progress, CancellationToken cancel )
	{
		var result = new StudioResult();
		var sourcePath = Library.Resolve( r.Image );
		using var source = Pictures.Load( sourcePath );
		using var mask = !string.IsNullOrWhiteSpace( r.MaskFile )
			? Pictures.Resize( Pictures.Load( Library.Resolve( r.MaskFile ) ), source.Width, source.Height )
			: Drawings.Mask( source.Width, source.Height, r.Area, 4 );
		var bounds = Pictures.MaskBounds( mask ) ?? throw new ArgumentException( "The area to fix is empty." );

		// The engine paints the area (plus some context) at about 640 px, then it is scaled back and blended in.
		var box = new Box( bounds.X - r.Padding, bounds.Y - r.Padding, bounds.Width + r.Padding * 2, bounds.Height + r.Padding * 2 ).Clamp( source.Width, source.Height );
		var scale = 640.0 / Math.Max( box.Width, box.Height );
		var pw = Math.Max( 256, (int)Math.Round( box.Width * scale / 8 ) * 8 );
		var ph = Math.Max( 256, (int)Math.Round( box.Height * scale / 8 ) * 8 );

		var id = ArtLibrary.NewId();
		var inputs = Path.Combine( Home.Inputs, id );
		Directory.CreateDirectory( inputs );
		using var cropOriginal = Pictures.Crop( source, box );
		using var cropMask = Pictures.Crop( mask, box );
		using ( var big = Pictures.Resize( cropOriginal, pw, ph ) )
			Pictures.SavePng( big, Path.Combine( inputs, "area.png" ) );
		using ( var bigMask = Pictures.Resize( cropMask, pw, ph ) )
			Pictures.SavePng( bigMask, Path.Combine( inputs, "area-mask.png" ) );
		Pictures.SavePng( mask, Path.Combine( inputs, "mask.png" ) );

		var parent = Library.Get( r.Image );
		var cast = Cast( r.Description, r.Characters ?? parent?.Characters, result );
		// A face repaint follows the face on the sheet: face/eye/hair words and the portrait reference only, so the
		// armour's veins and glow don't land on the skin.
		if ( Directions.IsFaceFix( r.Description ) && cast.Count > 0 )
		{
			cast = cast.Select( Directions.FaceOnly ).ToList();
			result.Warnings.Add( "Face repaint: following the face on the sheet and its portrait reference (armour and weapon words left out)." );
		}
		if ( NanoBanana.Active( Home ) )
			return await FixNano( r, sourcePath, source, mask, bounds, cast, parent, result, progress, cancel );
		var built = PromptBuilder.Build( Directions.Rewrite( r.Description, cast ), string.IsNullOrWhiteSpace( r.Mastery ) ? parent?.Mastery : r.Mastery, cast, StyleRules.Load( Home ) );
		var job = new GenerateJob
		{
			Prompt = built.Positive,
			NegativePrompt = Join( built.Negative, r.Avoid ),
			Width = pw,
			Height = ph,
			Draft = r.Draft,
			Steps = r.Draft ? 6 : Math.Max( 30, Quality().Steps ),
			Cfg = r.Draft ? 1.5 : Quality().Cfg,
			Sampler = Quality().Sampler,
			Scheduler = Quality().Scheduler,
			Attention = Quality().Attention,
			Seeds = Seeds( r.Seed, r.Count ),
			InitImage = Path.Combine( inputs, "area.png" ),
			MaskImage = Path.Combine( inputs, "area-mask.png" ),
			Strength = r.Strength,
		};
		AddReferences( job, cast, r.UseReferences, r.ReferenceStrength, r.ExtraReferences, result );
		AddLoras( job, cast );

		await Run( job, result, progress, cancel, ( file, seed ) =>
		{
			// Blend the painted area back into the whole picture; outside the mask stays untouched.
			using var painted = Pictures.Load( file );
			using var back = Pictures.Resize( painted, box.Width, box.Height );
			using var blended = Pictures.KeepOutsideMask( cropOriginal, back, cropMask, 4 );
			using var whole = source.Copy();
			using ( var canvas = new SKCanvas( whole ) )
				canvas.DrawBitmap( blended, box.X, box.Y );
			Pictures.SavePng( whole, file );
			return new ArtRecord { Kind = "fix", Parent = parent?.Id ?? sourcePath, By = r.By, Description = r.Description, Area = bounds.ToString() };
		}, keepCharacters: Names( cast, parent ) );
		await ScrubAll( result, progress, cancel );
		return result;
	}

	// ---------------------------------------------------------------- vary / finish

	public async Task<StudioResult> Rework( ReworkRequest r, IProgress<EngineProgress> progress, CancellationToken cancel )
	{
		var result = new StudioResult();
		var sourcePath = Library.Resolve( r.Image );
		var parent = Library.Get( r.Image );
		using var source = Pictures.Load( sourcePath );
		var finish = string.Equals( r.Kind, "finish", StringComparison.OrdinalIgnoreCase );
		var scale = 1.0;
		var cast = Cast( r.Description, r.Characters ?? parent?.Characters, result );

		string prompt, negative;
		if ( string.IsNullOrWhiteSpace( r.Description ) && parent is not null && parent.Prompt.Length > 0 )
		{
			prompt = parent.Prompt;
			negative = parent.NegativePrompt;
		}
		else
		{
			var built = PromptBuilder.Build( string.IsNullOrWhiteSpace( r.Description ) ? parent?.Description : r.Description,
				string.IsNullOrWhiteSpace( r.Mastery ) ? parent?.Mastery : r.Mastery, cast, StyleRules.Load( Home ) );
			prompt = built.Positive;
			negative = built.Negative;
		}

		if ( finish )
		{
			// A picture from outside the library becomes a record first, so the finished one can point to it.
			parent ??= Library.Add( new ArtRecord { Kind = "import", By = r.By, Description = r.Description ?? "", Note = sourcePath }, sourcePath );
			var q = Quality();
			if ( r.DetailStrength is double ds )
				q.DetailStrength = ds;
			var loras = cast.Where( c => !string.IsNullOrWhiteSpace( c.Lora ) && File.Exists( c.Lora ) ).Select( c => new LoraUse( c.Lora, c.LoraWeight ) ).ToList();
			var started = DateTime.UtcNow;
			result.Prompt = prompt;
			result.NegativePrompt = negative;
			var longSide = Math.Max( source.Width, source.Height );
			var finishScale = r.FinalSize is int fs && fs > 0 ? (double)fs / longSide
				: r.Scale ?? (q.FinalSize > 0 ? (double)q.FinalSize / longSide : q.Scale);
			finishScale = Math.Clamp( finishScale, 1.0, 4.0 );
			var planQ = q.Copy();
			planQ.Scale = finishScale;
			// An older or imported picture may still carry invented signatures: clean them before enlarging.
			var cleanFirst = q.CleanCorners && Math.Max( source.Width, source.Height ) <= 1100 && !(parent.Note ?? "").Contains( "corners cleaned" );
			var plan = new JobPlan( progress, FinishWork( planQ, source.Width, source.Height ) + (cleanFirst ? CornerWork( q ) : 0) );
			if ( cleanFirst )
				await CleanCorners( parent, r.Mastery, plan, "", cancel, result );
			result.Records.Add( await Enhance( parent, prompt, negative, q, finishScale, loras, r.By, plan, "", cancel, result ) );
			await FaceAll( result, cast, false, progress, cancel, r.By );
			await ScrubAll( result, progress, cancel );
			result.Took = DateTime.UtcNow - started;
			return result;
		}

		// Keep the picture's own shape.
		var w = (int)Math.Round( source.Width * scale / 8 ) * 8;
		var h = (int)Math.Round( source.Height * scale / 8 ) * 8;
		var job = new GenerateJob
		{
			Prompt = prompt,
			NegativePrompt = negative,
			Width = w,
			Height = h,
			Draft = r.Draft,
			Steps = r.Draft ? 6 : finish ? 24 : 28,
			Cfg = r.Draft ? 1.5 : 7.0,
			Seeds = Seeds( r.Seed, r.Count ),
			InitImage = sourcePath,
			Strength = finish ? Math.Min( r.Strength, 0.4 ) : r.Strength,
			TiledVae = w * h > 800 * 600,
		};
		AddReferences( job, cast, r.UseReferences, null, null, result );
		AddLoras( job, cast );
		await Run( job, result, progress, cancel, ( file, seed ) => new ArtRecord
		{
			Kind = finish ? "finish" : "vary",
			Parent = parent?.Id ?? sourcePath,
			By = r.By,
			Description = string.IsNullOrWhiteSpace( r.Description ) ? parent?.Description ?? "" : r.Description,
		}, keepCharacters: Names( cast, parent ) );
		if ( Quality().CleanCorners && w * h <= 1100 * 800 )
			foreach ( var made in result.Records.ToList() )
				await CleanCorners( made, r.Mastery, null, "", cancel, result, r.Draft );
		await ScrubAll( result, progress, cancel );
		return result;
	}

	/// <summary>A character's look cut to its first part (body, colours), enough to place them in a group scene.</summary>
	static string ShortLook( CharacterSheet c )
	{
		var look = (c.Look ?? "").Trim();
		var words = look.Split( ',' ).Select( x => x.Trim() ).Where( x => x.Length > 0 ).Take( 4 );
		return words.Any() ? string.Join( ", ", words ) : c.Name;
	}

	static List<string> Names( List<CharacterSheet> cast, ArtRecord parent ) =>
		cast.Count > 0 ? cast.Select( c => c.Name ).ToList() : parent?.Characters ?? new List<string>();

	// ---------------------------------------------------------------- card art

	/// <summary>Crops a picture to the card art window and sets it as the card's art in the game folder.</summary>
	public (string Relative, GameCard Card) UseAsCardArt( string image, string cardName, double focusX = 0.5, double focusY = 0.5, double zoom = 1.0 )
	{
		var game = Game() ?? throw new InvalidOperationException( "The game folder was not found (Setup tab)." );
		var all = game.All();
		var card = game.Find( all, cardName ) ?? throw new ArgumentException( $"No card called \"{cardName}\"." );
		var path = Library.Resolve( image );
		using var source = Pictures.Load( path );
		var box = Pictures.AspectBox( source.Width, source.Height, Pictures.CardArtAspect, focusX, focusY, zoom );
		using var cropped = Pictures.Crop( source, box );
		var relative = game.SetArt( card, cropped, Home.Backups );
		var record = Library.Get( image );
		if ( record is not null )
		{
			record.UsedOn.Add( card.Name );
			Library.Save( record );
		}
		Home.Log( $"card art: {card.Name} <- {path} ({box})" );
		return (relative, card);
	}

	/// <summary>
	/// Adds a character's card art as references: each listed crop (body, weapon...) once, then any listed card
	/// without a crop as a whole picture. Returns how many were added.
	/// </summary>
	public int AddCardRefs( CharacterSheet sheet )
	{
		var game = Game();
		if ( game is null )
			return 0;
		var all = game.All();
		var added = 0;
		var crops = sheet.CardCrops.Count > 0 ? sheet.CardCrops : sheet.Cards.Select( c => new CardCrop { Card = c, Shows = "card art: " + c } ).ToList();
		foreach ( var crop in crops )
		{
			var shows = string.IsNullOrWhiteSpace( crop.Shows ) ? "card art: " + crop.Card : crop.Shows;
			if ( sheet.Refs.Any( x => x.Shows.Equals( shows, StringComparison.OrdinalIgnoreCase ) ) )
				continue;
			var card = game.Find( all, crop.Card );
			var art = card is null ? null : game.ArtPath( card );
			if ( art is null )
				continue;
			Box? box = null;
			var parts = (crop.Box ?? "").Split( ',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries );
			if ( parts.Length == 4 && parts.All( p => int.TryParse( p, out _ ) ) )
				box = new Box( int.Parse( parts[0] ), int.Parse( parts[1] ), int.Parse( parts[2] ), int.Parse( parts[3] ) );
			Characters.AddRef( sheet, art, box, shows, crop.UseAsReference );
			added++;
		}
		return added;
	}

	/// <summary>Adds card art references to every character that has none yet (first run, or after a new sheet).</summary>
	public int AddMissingCardRefs() => Characters.All().Where( c => c.Refs.Count == 0 ).Sum( AddCardRefs );

	/// <summary>Saves a guide picture (sketch or pose) or a mask into the inputs folder and returns its path.</summary>
	public string SaveInput( SKBitmap picture, string name )
	{
		var folder = Path.Combine( Home.Inputs, DateTime.Now.ToString( "yyyy-MM-dd" ) );
		var path = Path.Combine( folder, $"{name}-{DateTime.Now:HHmmss}-{Random.Shared.Next( 0x100, 0xFFF ):x3}.png" );
		Pictures.SavePng( picture, path );
		return path;
	}

	// ---------------------------------------------------------------- sheet pictures from the card art

	/// <summary>
	/// The character cut out of their first reference picture (normally the card art), trimmed to their outline.
	/// Without the background remover the whole picture is used. Null when the sheet has no pictures.
	/// </summary>
	SKBitmap SheetSource( CharacterSheet sheet, StudioResult result )
	{
		var path = Characters.ActiveRefs( sheet ).FirstOrDefault() ?? sheet.Refs.Select( x => Characters.RefPath( sheet, x ) ).FirstOrDefault( File.Exists );
		if ( path is null )
		{
			result.Warnings.Add( $"{sheet.Name} has no reference pictures, so the sheet was painted from the description only. Add their card art first." );
			return null;
		}
		using var picture = Pictures.Load( path );
		if ( !ModelCatalog.IsInstalled( Home, ModelCatalog.Cutout ) )
		{
			result.Warnings.Add( "Get the Background remover (Setup) for cleaner sheet pictures: the card art's scenery was kept." );
			return picture.Copy();
		}
		using var cut = BackgroundRemover.Remove( picture, ModelCatalog.PathOf( Home, ModelCatalog.Cutout ) );
		return Video.CutInRenderer.Trim( cut );
	}

	/// <summary>
	/// For each view: the part of the character to start from (top and bottom as shares of their height), how much
	/// the engine may change (img2img strength) and how firmly their outlines are kept (Canny guide, 0 = none).
	/// </summary>
	public static ((double Top, double Bottom) Crop, double Strength, double Outline) SheetStart( string view ) => view switch
	{
		"front" => ((0, 1), 0.42, 0.55),
		"face" => ((0, 0.36), 0.45, 0.5),
		"outfit" => ((0.12, 0.62), 0.45, 0.5),
		"weapon" => ((0, 1), 0.62, 0),
		"side" => ((0, 1), 0.74, 0),
		"back" => ((0, 1), 0.78, 0),
		_ => ((0, 1), 0.6, 0),
	};

	/// <summary>
	/// Places part of the cut-out character, as large as fits, on the plain grey sheet backdrop. The band is trimmed
	/// to what is visible in it; a head band (face) is narrowed to a square around the highest point of the figure.
	/// </summary>
	public static SKBitmap SheetCanvas( SKBitmap character, (double Top, double Bottom) crop, int width, int height, bool square = false )
	{
		var top = (int)(character.Height * Math.Clamp( crop.Top, 0, 1 ));
		var bottom = Math.Max( top + 1, (int)(character.Height * Math.Clamp( crop.Bottom, 0, 1 )) );
		var source = AlphaBounds( character, new SKRectI( 0, top, character.Width, bottom ) );
		if ( square && source.Width > source.Height )
		{
			// Centre on the figure's highest opaque pixels (the head of a standing character).
			// Wide creatures (dragons with spread wings) face the viewer with the head in the middle.
			var cx = character.Width > character.Height * 1.2 ? character.Width / 2 : TopCentreX( character, source );
			var half = source.Height / 2;
			var left = Math.Clamp( cx - half, source.Left, source.Right - source.Height );
			source = new SKRectI( left, source.Top, left + source.Height, source.Bottom );
		}
		var canvasBitmap = new SKBitmap( width, height, SKColorType.Rgba8888, SKAlphaType.Premul );
		using var canvas = new SKCanvas( canvasBitmap );
		canvas.Clear( new SKColor( 0x80, 0x80, 0x82 ) );
		var margin = 0.05;
		var scale = Math.Min( width * (1 - margin * 2) / source.Width, height * (1 - margin * 2) / source.Height );
		var dw = (float)(source.Width * scale);
		var dh = (float)(source.Height * scale);
		var dest = SKRect.Create( (width - dw) / 2, (height - dh) / 2, dw, dh );
		using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
		canvas.DrawBitmap( character, source, dest, paint );
		return canvasBitmap;
	}

	static SKRectI AlphaBounds( SKBitmap bitmap, SKRectI within )
	{
		int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
		for ( var y = within.Top; y < within.Bottom; y++ )
			for ( var x = within.Left; x < within.Right; x++ )
				if ( bitmap.GetPixel( x, y ).Alpha > 40 )
				{
					minX = Math.Min( minX, x );
					maxX = Math.Max( maxX, x );
					minY = Math.Min( minY, y );
					maxY = Math.Max( maxY, y );
				}
		return maxX < 0 ? within : new SKRectI( minX, minY, maxX + 1, maxY + 1 );
	}

	/// <summary>
	/// The x of the densest column mass in the area (head and hair are thick from top to bottom of a head band;
	/// a raised sword hilt or an arm is thin), smoothed over a third of the band's height.
	/// </summary>
	static int TopCentreX( SKBitmap bitmap, SKRectI area )
	{
		var counts = new int[area.Width];
		for ( var x = area.Left; x < area.Right; x++ )
			for ( var y = area.Top; y < area.Bottom; y++ )
				if ( bitmap.GetPixel( x, y ).Alpha > 40 )
					counts[x - area.Left]++;
		var window = Math.Max( 1, area.Height / 3 );
		var best = area.MidX;
		long bestSum = -1;
		long sum = 0;
		for ( var i = 0; i < counts.Length; i++ )
		{
			sum += counts[i];
			if ( i >= window )
				sum -= counts[i - window];
			if ( i >= window - 1 && sum > bestSum )
			{
				bestSum = sum;
				best = area.Left + i - window / 2;
			}
		}
		return best;
	}

	// ---------------------------------------------------------------- shared steps

	/// <summary>
	/// The characters in a picture, each as a copy changed by what the description asks for this picture only
	/// ("remove Nyxara's armour", "put her hair up"); the rest of their sheet stays as it is.
	/// </summary>
	List<CharacterSheet> Cast( string description, List<string> names, StudioResult result )
	{
		var cast = Named( description, names, result );
		var changes = Directions.Read( description, cast );
		var changed = cast.Select( c => Directions.Apply( c, changes[c.Id] ) ).ToList();
		foreach ( var c in cast.Where( c => changes[c.Id].Any ) )
		{
			var ch = changes[c.Id];
			var what = new[] { ch.Outfit ? "outfit" : null, ch.Hair ? "hairstyle" : null, ch.NoWeapon ? "no weapon" : null, ch.Cape ? "cape" : null }.Where( x => x is not null );
			result.Warnings.Add( $"{c.Name}: following your directions for {string.Join( ", ", what )}; face, colours and body stay as on their sheet." );
		}
		return changed;
	}

	List<CharacterSheet> Named( string description, List<string> names, StudioResult result )
	{
		var all = Characters.All();
		if ( names is null )
			return PromptBuilder.Mentioned( description, all );
		var cast = new List<CharacterSheet>();
		foreach ( var n in names )
		{
			var c = Characters.Find( n );
			if ( c is null )
				result.Warnings.Add( $"No character sheet for \"{n}\" yet; it was described from the words only." );
			else if ( !cast.Contains( c ) )
				cast.Add( c );
		}
		return cast;
	}

	void AddReferences( GenerateJob job, List<CharacterSheet> cast, bool use, double? strength, List<string> extra, StudioResult result )
	{
		var wanted = new List<Reference>();
		if ( use )
		{
			// One character: up to two of their references. Several: one each, softer, because a reference
			// colours the whole picture (use a fix per character for a strict look).
			var perCharacter = cast.Count <= 1 ? 2 : 1;
			foreach ( var c in cast )
			{
				var s = strength ?? (cast.Count <= 1 ? c.RefStrength : Math.Min( c.RefStrength, 0.4 ));
				// Card art holds the weapon: with no weapon asked for, the look-alike pull stays soft so it can't paint
				// the sword back in (a trained LoRA carries the identity instead).
				if ( c.WeaponHidden && strength is null )
					s = Math.Min( s, 0.45 );
				foreach ( var path in Characters.ActiveRefs( c ).Take( perCharacter ) )
					wanted.Add( new Reference( path, perCharacter == 2 ? s * 0.7 : s ) );
			}
		}
		foreach ( var e in extra ?? new() )
			wanted.Add( new Reference( Library.Resolve( e ), strength ?? 0.5 ) );
		if ( wanted.Count == 0 )
			return;
		if ( !ModelCatalog.IsInstalled( Home, ModelCatalog.IpAdapter ) || !ModelCatalog.IsInstalled( Home, ModelCatalog.ClipVision ) )
		{
			result.Warnings.Add( "Reference pictures were skipped: the look-alike models are not installed (Setup tab)." );
			return;
		}
		job.References.AddRange( wanted.Take( 4 ) );
	}

	void AddLoras( GenerateJob job, List<CharacterSheet> cast )
	{
		foreach ( var c in cast )
		{
			if ( !string.IsNullOrWhiteSpace( c.Lora ) && File.Exists( c.Lora ) )
				job.Loras.Add( new LoraUse( c.Lora, c.LoraWeight ) );
			else
			{
				// A fusion or Inspired form without its own LoRA borrows its parts' LoRAs, softer.
				foreach ( var part in c.Combines.Select( Characters.Find ).Where( p => p is not null && !string.IsNullOrWhiteSpace( p.Lora ) && File.Exists( p.Lora ) ) )
					job.Loras.Add( new LoraUse( part!.Lora, Math.Min( 0.5, part.LoraWeight ) ) );
			}
		}
		job.Loras = job.Loras.GroupBy( l => l.Path ).Select( g => g.First() ).Take( 4 ).ToList();
	}

	static List<long> Seeds( long? seed, int count )
	{
		count = Math.Clamp( count, 1, 4 );
		var first = seed ?? Random.Shared.NextInt64( 1, int.MaxValue );
		return Enumerable.Range( 0, count ).Select( i => first + i ).ToList();
	}

	/// <summary>A size with the same pixel count as w x h but the picture's own proportions, in steps of 64.</summary>
	public static (int Width, int Height) KeepShape( string picture, int w, int h )
	{
		using var codec = string.IsNullOrEmpty( picture ) || !File.Exists( picture ) ? null : SKCodec.Create( picture );
		if ( codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0 )
			return (w, h);
		var ratio = (double)codec.Info.Width / codec.Info.Height;
		var area = (double)w * h;
		var nw = Math.Max( 64, (int)Math.Round( Math.Sqrt( area * ratio ) / 64 ) * 64 );
		var nh = Math.Max( 64, (int)Math.Round( Math.Sqrt( area / ratio ) / 64 ) * 64 );
		return (nw, nh);
	}

	static string Join( string a, string b ) =>
		string.IsNullOrWhiteSpace( b ) ? a : string.IsNullOrWhiteSpace( a ) ? b : a + ", " + b;

	async Task Run( GenerateJob job, StudioResult result, IProgress<EngineProgress> progress, CancellationToken cancel,
		Func<string, long, ArtRecord> makeRecord, List<string> keepCharacters = null )
	{
		var folder = Path.Combine( Home.Jobs, ArtLibrary.NewId() );
		var hadAddOns = job.References.Count > 0 || job.Guide != GuideKind.None || job.Loras.Count > 0;
		var run = await EngineRunner.Run( Home, job, folder, progress, cancel );
		if ( job.Xl && hadAddOns && !result.Warnings.Any( w => w.StartsWith( "Painted with DreamShaper XL" ) ) )
			result.Warnings.Add( "Painted with DreamShaper XL Turbo: look-alike references, guides and LoRAs are SD 1.5 only and were left out." );
		result.Prompt = job.Prompt;
		result.NegativePrompt = job.NegativePrompt;
		result.Took = run.Took;
		result.EngineLog = EngineRunner.Tail( run.Log, 15 );
		if ( !run.Ok && run.Images.Count == 0 )
			throw new InvalidOperationException( "The engine stopped without a picture:" + Environment.NewLine + result.EngineLog );
		if ( !run.Ok )
			result.Warnings.Add( "The engine reported a problem; some pictures may be missing." );

		for ( var i = 0; i < run.Images.Count; i++ )
		{
			var file = run.Images[i];
			var seed = job.Seeds[Math.Min( i, job.Seeds.Count - 1 )];
			var record = makeRecord( file, seed );
			record.Mastery = string.IsNullOrWhiteSpace( record.Mastery ) ? GuessMastery( job ) : record.Mastery;
			record.Prompt = job.Prompt;
			record.NegativePrompt = job.NegativePrompt;
			record.Seed = seed;
			record.Steps = job.Steps;
			record.Cfg = job.Cfg;
			record.Draft = job.Draft;
			record.Strength = string.IsNullOrEmpty( job.InitImage ) ? 0 : job.Strength;
			record.Guide = job.Guide == GuideKind.None ? "" : job.Guide.ToString();
			record.References = job.References.Select( x => x.Image ).ToList();
			record.Seconds = Math.Round( run.Took.TotalSeconds / Math.Max( 1, run.Images.Count ), 1 );
			if ( record.Characters.Count == 0 && keepCharacters is not null )
				record.Characters.AddRange( keepCharacters );
			result.Records.Add( Library.Add( record, file ) );
		}
	}

	static string GuessMastery( GenerateJob job ) =>
		MasteryStyles.All.Skip( 1 ).FirstOrDefault( m => m.Words.Length > 0 && job.Prompt.Contains( m.Words, StringComparison.Ordinal ) )?.Name ?? "";
}

/// <summary>
/// The whole job's plan for the live tracker: each stage (painting, corner clean-up, enlarging, detail passes)
/// has a weight (pixels x steps), so progress and time left cover the whole job, not just the current run.
/// </summary>
public sealed class JobPlan
{
	readonly IProgress<EngineProgress> _outer;
	readonly DateTime _started = DateTime.UtcNow;
	readonly double _total;
	double _done;
	double _current;

	public JobPlan( IProgress<EngineProgress> outer, double total )
	{
		_outer = outer;
		_total = Math.Max( 1e-6, total );
	}

	/// <summary>Work units: megapixels x steps.</summary>
	public static double Work( double width, double height, double steps ) => width * height * Math.Max( 1, steps ) / 1e6;

	/// <summary>Starts the next stage; the previous one counts as done.</summary>
	public IProgress<EngineProgress> Stage( string label, double weight )
	{
		_done += _current;
		_current = weight;
		var start = _done;
		return new StageProgress( this, label, start, weight );
	}

	sealed class StageProgress( JobPlan plan, string label, double start, double weight ) : IProgress<EngineProgress>
	{
		public void Report( EngineProgress p )
		{
			if ( plan._outer is null )
				return;
			var f = p.RunFraction;
			var overall = Math.Clamp( (start + weight * Math.Max( 0, f )) / plan._total, 0, 1 );
			var stage = p.Steps > 0 || string.IsNullOrWhiteSpace( p.Stage ) || p.Stage == "Painting" ? label : $"{label}: {p.Stage}";
			plan._outer.Report( p with { Stage = stage, Overall = overall, Elapsed = (DateTime.UtcNow - plan._started).TotalSeconds } );
		}
	}
}
