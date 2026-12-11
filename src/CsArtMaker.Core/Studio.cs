// Copyright (c) 2026 Niduus. All rights reserved.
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
	public int Count { get; set; } = 1;
	public long? Seed { get; set; }
	public bool Draft { get; set; }
	public bool UseReferences { get; set; }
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
public sealed class Studio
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
		var built = PromptBuilder.Build( r.Description, r.Mastery, cast, StyleRules.Load( Home ), r.HouseStyle );
		var q = Quality();
		var (w, h) = q.SizeFor( r.Shape );
		var job = new GenerateJob
		{
			Prompt = built.Positive,
			NegativePrompt = Join( built.Negative, r.Avoid ),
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
		}
		if ( r.Guide != GuideKind.None )
		{
			job.Guide = r.Guide;
			job.GuideImage = Library.Resolve( r.GuideImage );
			job.GuideStrength = r.GuideStrength;
		}
		AddReferences( job, cast, r.UseReferences, r.ReferenceStrength, r.ExtraReferences, result );
		AddLoras( job, cast );

		var finish = !r.Draft && (r.Finish ?? q.FinishNew);
		await Run( job, result, finish ? Relabel( progress, "First picture" ) : progress, cancel, ( file, seed ) => new ArtRecord
		{
			Kind = string.IsNullOrWhiteSpace( r.StartFrom ) ? "create" : "vary",
			Parent = r.StartFrom ?? "",
			By = r.By,
			Description = r.Description,
		}, keepCharacters: cast.Select( c => c.Name ).ToList() );

		if ( finish )
		{
			var bases = result.Records.ToList();
			result.Records.Clear();
			for ( var i = 0; i < bases.Count; i++ )
			{
				var label = bases.Count > 1 ? $"Finishing picture {i + 1} of {bases.Count}" : "Finishing";
				result.Records.Add( await Enhance( bases[i], bases[i].Prompt, bases[i].NegativePrompt, q, q.Scale, job.Loras, r.By, Relabel( progress, label ), cancel, result ) );
			}
			result.Warnings.Add( $"First pictures (before finishing): {string.Join( ", ", bases.Select( b => b.Id ) )}" );
		}
		return result;
	}

	/// <summary>The quality settings in use (Settings tab), kept in safe ranges.</summary>
	public QualitySettings Quality() => (ArtSettings.Load( Home ).Quality ?? QualitySettings.Preset( QualitySettings.HighDetail )).Clamped();

	// ---------------------------------------------------------------- finishing

	/// <summary>
	/// Enlarges a picture (ESRGAN when installed) and repaints it tile by tile for detail, DetailPasses times.
	/// Tiles keep each engine run small enough for an 8 GB card at any final size.
	/// </summary>
	public async Task<ArtRecord> Enhance( ArtRecord parent, string prompt, string negative, QualitySettings q, double scale, List<LoraUse> loras,
		string by, IProgress<EngineProgress> progress, CancellationToken cancel, StudioResult result )
	{
		q = q.Clamped();
		var started = DateTime.UtcNow;
		var sourcePath = Library.PngPath( parent );
		using var source = Pictures.Load( sourcePath );
		scale = Math.Clamp( scale, 1.0, 3.0 );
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
						Relabel( progress, "Enlarging" ), cancel );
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
				var label = q.DetailPasses > 1 ? $"Adding detail (pass {pass + 1} of {q.DetailPasses})" : "Adding detail";
				var run = await EngineRunner.Run( Home, job, Path.Combine( passFolder, "out" ), Relabel( progress, label ), cancel );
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
				Note = $"{q.Name}: x{scale:0.##}, {q.DetailPasses} detail pass(es)",
				Seconds = Math.Round( (DateTime.UtcNow - started).TotalSeconds, 1 ),
			};
			return Library.Add( record, current );
		}
		finally
		{
			current?.Dispose();
		}
	}

	/// <summary>Puts a label in front of the engine's own stage text (e.g. "Adding detail: step 4/14").</summary>
	static IProgress<EngineProgress> Relabel( IProgress<EngineProgress> inner, string label ) => inner is null ? null : new Relabeled( inner, label );

	sealed class Relabeled( IProgress<EngineProgress> inner, string label ) : IProgress<EngineProgress>
	{
		public void Report( EngineProgress p ) => inner.Report( p with { Stage = p.Steps > 0 ? label : $"{label}: {p.Stage}" } );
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
		var built = PromptBuilder.Build( r.Description, string.IsNullOrWhiteSpace( r.Mastery ) ? parent?.Mastery : r.Mastery, cast, StyleRules.Load( Home ) );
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
			result.Records.Add( await Enhance( parent, prompt, negative, q, r.Scale ?? q.Scale, loras, r.By, progress, cancel, result ) );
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
		return result;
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

	// ---------------------------------------------------------------- shared steps

	List<CharacterSheet> Cast( string description, List<string> names, StudioResult result )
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

	static void AddLoras( GenerateJob job, List<CharacterSheet> cast )
	{
		foreach ( var c in cast.Where( c => !string.IsNullOrWhiteSpace( c.Lora ) && File.Exists( c.Lora ) ) )
			job.Loras.Add( new LoraUse( c.Lora, c.LoraWeight ) );
	}

	static List<long> Seeds( long? seed, int count )
	{
		count = Math.Clamp( count, 1, 4 );
		var first = seed ?? Random.Shared.NextInt64( 1, int.MaxValue );
		return Enumerable.Range( 0, count ).Select( i => first + i ).ToList();
	}

	static string Join( string a, string b ) =>
		string.IsNullOrWhiteSpace( b ) ? a : string.IsNullOrWhiteSpace( a ) ? b : a + ", " + b;

	async Task Run( GenerateJob job, StudioResult result, IProgress<EngineProgress> progress, CancellationToken cancel,
		Func<string, long, ArtRecord> makeRecord, List<string> keepCharacters = null )
	{
		var folder = Path.Combine( Home.Jobs, ArtLibrary.NewId() );
		var run = await EngineRunner.Run( Home, job, folder, progress, cancel );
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
