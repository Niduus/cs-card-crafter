// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsArtMaker.Characters;
using CsArtMaker.Engine;
using CsArtMaker.Imaging;
using CsArtMaker.Library;
using CsArtMaker.Prompting;
using CsArtMaker.Setup;
using SkiaSharp;

namespace CsArtMaker.Mcp;

/// <summary>What a tool call returns: text, and pictures for Claude to look at.</summary>
public sealed class ToolReply
{
	public StringBuilder Text { get; } = new();
	public List<(byte[] Bytes, string Mime)> Images { get; } = new();
	public bool IsError { get; set; }

	public ToolReply Line( string s )
	{
		Text.AppendLine( s );
		return this;
	}

	public static ToolReply Error( string s ) => new ToolReply { IsError = true }.Line( s );
}

/// <summary>
/// The helper's tools: everything Claude needs to make Chaos Spells art on this PC. Claude describes, the PC
/// paints, Claude looks at the result and fixes it. Corrections go into the character sheets and style rules
/// so they are kept for every later picture.
/// </summary>
public sealed class ArtTools
{
	readonly Studio _studio;
	readonly JobList _jobs = new();
	public ArtTools( Studio studio ) => _studio = studio;

	ArtHome Home => _studio.Home;

	public const string Instructions =
		"CS Art Maker paints Chaos Spells card art on this PC (DreamShaper 8, SD 1.5, AMD RX 580 through Vulkan: about a minute per image, " +
		"a two-character scene with fixes takes 5-10 minutes). Workflow: 1) art_status. 2) Read the character sheets of everyone in the scene " +
		"(read_character) and follow them; never invent our characters' looks. 3) create a few drafts (draft=true is ~4x faster) or plain pictures " +
		"with finish=false at shape=card (a finished picture takes several minutes; the person's quality settings finish new pictures by default). " +
		"4) view each result with grid=true and check hands, faces, weapons, the sheet's Must/Never rules. 5) fix wrong areas with fix (shapes in " +
		"picture pixels; describe what the area should show; for a character's weapon pass their 'sword up close' reference in extra_references). " +
		"For two characters: create the scene with a pose or sketch guide (sketch_guide), then fix each character's area with only that " +
		"character named so their own references apply. 6) rework kind=finish for the final high-detail version (fix hands/faces BEFORE finishing; " +
		"small fixes can still be done on the finished picture). 7) use_as_card_art only when the person " +
		"asked for it. Whenever the person corrects something (\"her sword has a chain\"), save it with add_note on that character (or 'all') " +
		"so it is never needed again. Design first, bake last: settle pose, armour and look with drafts and make_sheet views (about a minute " +
		"each) before any finished picture. For transparent art use create no_background=true or remove_background. Only use our own art as references.";

	// ------------------------------------------------------------------ tool list

	public JsonArray List() => new()
	{
		Tool( "art_status", "What is installed (engine, models, game folder), how long an image takes here, running jobs and how to work.", Obj() ),
		Tool( "list_characters", "Every character sheet: name, aliases, Mastery, how many references and notes.", Obj() ),
		Tool( "read_character", "One character sheet in full (look, must/never rules, every correction note, references). Set show_refs to see the reference pictures.",
			Obj( ("name", Str( "Character name or alias" )), ("show_refs", Bool( "Include the reference pictures" )) ), "name" ),
		Tool( "save_character", "Create a character sheet or change fields of one. Lists replace the old list when given. Our characters only.",
			Obj( ("name", Str( "Character name (finds an existing sheet by name or alias)" )), ("aliases", StrList( "Other names" )),
				("cards", StrList( "Card names showing this character" )), ("mastery", Str( "Mastery" )), ("about", Str( "Who they are (for people)" )),
				("look", Str( "Their look in engine words: body, colours, clothing, weapon" )), ("must", StrList( "Things every picture of them must have" )),
				("never", StrList( "Things a picture of them must never have" )), ("combines", StrList( "Fusion/Inspired forms: the characters this one combines" )), ("ref_strength", Num( "Reference pull 0.4 loose .. 0.9 strict (default 0.6)" )),
				("card_crops", Arr( "Parts of card art to use as references: {card, box 'x,y,w,h', shows, use_as_reference}", Obj( ("card", Str( "" )), ("box", Str( "" )), ("shows", Str( "" )), ("use_as_reference", Bool( "" )) ) )),
				("parts", Arr( "Design sheet parts (replaces the list): every armour piece, body feature, detail/pattern and weapon part with short notes. group: armour, body, detail or weapon (the first weapon part names the weapon). picture: optional ref (ref:N or words from its 'shows').",
					Obj( ("name", Str( "" )), ("group", Str( "" )), ("notes", StrList( "" )), ("picture", Str( "" )) ) )),
				("palette", Arr( "Design sheet colour palette (replaces the list)", Obj( ("name", Str( "" )), ("hex", Str( "#RRGGBB" )) ) )),
				("locks", Arr( "Design locks (replaces the typed list): a part (eyes, hair, armour, scales, wings, horns, cape, skin, or any part) held to 'keep', with 'avoid' drifts it must never show. Parts with a colour in the look are locked automatically; a typed lock replaces that part's automatic one. Empty avoid = every other colour.", Obj( ("part", Str( "" )), ("keep", Str( "" )), ("avoid", StrList( "" )) ) )),
				("status", Str( "Design status: Draft or Approved" )) ), "name" ),
		Tool( "make_design_sheet", "Draw the character's design sheet in the house format (title + status, front/3-4/side/back views, portrait, eye, every part with its notes, weapon full view + part close-ups, palette) from their reference pictures and parts. About a second, CPU. Empty slots name the missing picture. Saved to the library as a design-sheet picture.",
			Obj( ("character", Str( "" )) ), "character" ),
		Tool( "add_note", "Keep a correction or wish so it applies to every later picture. character='all' for every picture. add_words/avoid_words go into the prompts.",
			Obj( ("character", Str( "Character name, or 'all'" )), ("text", Str( "The correction in plain words, as the person said it" )),
				("add_words", Str( "Words to add to prompts" )), ("avoid_words", Str( "Words to add to the avoid prompt" )), ("from", Str( "Who said it (default Niduus)" )) ), "character", "text" ),
		Tool( "add_reference", "Add a reference picture to a character: a library picture, a file, or card:<card name>, optionally a box 'x,y,w,h' of it.",
			Obj( ("character", Str( "" )), ("image", Str( "Library id, file path, or card:<card name>" )), ("box", Str( "x,y,w,h in the picture's pixels" )),
				("shows", Str( "What it shows, e.g. 'her sword up close'" )), ("use_as_reference", Bool( "Use it automatically in every picture of them (default true)" )) ), "character", "image", "shows" ),
		Tool( "list_cards", "Cards in the game (name, Mastery, whether it has art). search filters by name.", Obj( ("search", Str( "Part of a name" )) ) ),
		Tool( "view", "Look at a picture: library id, file path, card:<card name>, or ref:<character>/<n>. grid=true draws labelled pixel coordinates to aim fixes. box crops 'x,y,w,h'.",
			Obj( ("image", Str( "" )), ("grid", Bool( "Draw a coordinate grid" )), ("box", Str( "x,y,w,h to zoom into" )), ("max_size", Int( "Longest side sent (default 900)" )) ), "image" ),
		Tool( "create", "Paint new pictures from a description. Named characters' sheets and references apply automatically. Returns a job; results come back when done (or call job_status).",
			Obj( ("description", Str( "The scene in plain words (subject first)" )), ("mastery", Str( "Mastery mood: Ice, Fire, Storm, Myth, Life, Death, Balance, Shadow, Embraced, Spectre, Crimson, Light, Darkness, Masterless" )),
				("characters", StrList( "Characters in it (default: everyone named in the description)" )), ("shape", Str( "card (default), square, portrait, wide" )),
				("count", Int( "1-4 pictures (default 2)" )), ("seed", Int( "Repeatable seed" )), ("draft", Bool( "Fast rough draft" )),
				("start_from", Str( "Start from this picture (id or file) instead of noise" )), ("strength", Num( "With start_from: 0.3 keep .. 0.8 change a lot" )),
				("guide", Str( "pose, scribble or canny" )), ("guide_image", Str( "Guide picture (from sketch_guide, or any picture for canny)" )), ("guide_strength", Num( "0.5 .. 1.0" )),
				("use_references", Bool( "Use the characters' reference pictures (default true)" )), ("reference_strength", Num( "Override reference pull" )),
				("extra_references", StrList( "More reference pictures (ids, files, card:<name>, ref:<character>/<n>)" )),
				("avoid", Str( "Extra things to avoid" )), ("final_size", Int( "Final long side in px when finishing (default: Settings, e.g. 1536)" )), ("finish", Bool( "Enlarge + add detail right away (default: the person's Settings, normally on; drafts never finish)" )),
				("no_background", Bool( "Paint on a plain backdrop and cut the subject out: transparent PNG" )),
				("wait_seconds", Int( "Wait this long for the result (default 55)" )) ), "description" ),
		Tool( "fix", "Repaint one area of a picture: wrong hands, a plain sword, a face. Give the area as shapes in the picture's pixels. Keeps everything outside the area.",
			Obj( ("image", Str( "Library id or file" )),
				("area", Arr( "Shapes: {kind: rect [x,y,w,h] | ellipse [cx,cy,rx,ry] | polygon [x1,y1,...] | line [x1,y1,...] with width}", Obj( ("kind", Str( "" )), ("points", Arr( "", Num( "" ) )), ("width", Num( "" )), ("erase", Bool( "" )) ) )),
				("description", Str( "What the area should show" )), ("characters", StrList( "Characters in the area (their sheet and refs apply)" )),
				("mastery", Str( "" )), ("strength", Num( "0.3 touch up .. 0.75 redraw (default 0.55)" )), ("count", Int( "1-4 (default 2)" )), ("seed", Int( "" )),
				("draft", Bool( "" )), ("use_references", Bool( "" )), ("reference_strength", Num( "" )), ("extra_references", StrList( "" )),
				("avoid", Str( "" )), ("padding", Int( "Context pixels around the area (default 64)" )), ("wait_seconds", Int( "" )) ), "image", "area", "description" ),
		Tool( "compose_scene", "Group art (2-6 characters) made ONE BY ONE so nobody blends into anybody: a background (given or painted), each character painted alone with only their own sheet/refs/LoRA (or an existing picture of them), cut out, placed (x = feet centre 0..1, y = feet line 0..1, height = fraction of the scene), contact shadow + gentle light tint, then only a thin band at each outline is repainted. Use this, not create, whenever 2+ characters must stay 1:1. Afterwards stamp weapons with stamp_weapon and fix small things with fix.",
			Obj( ("background", Str( "Optional background picture (id or file)" )), ("background_description", Str( "Scene to paint behind them when no background is given" )),
				("mastery", Str( "" )), ("shape", Str( "card (default), wide, square" )),
				("figures", Arr( "The characters, back to front", Obj( ("character", Str( "" )), ("description", Str( "Pose/action for them alone, e.g. 'kneeling, head bowed'" )),
					("picture", Str( "Optional existing picture of them" )), ("x", Num( "Feet centre 0..1" )), ("y", Num( "Feet line 0..1 (default 0.95)" )),
					("height", Num( "Fraction of the scene height (default 0.8)" )), ("flip", Bool( "" )), ("layer", Int( "Higher = in front" )), ("seed", Int( "" )) ) )),
				("light_match", Num( "0 exact colours .. 1 scene tint (default 0.3)" )), ("shadows", Bool( "Contact shadows (default true)" )), ("blend_edges", Bool( "Repaint outlines (default true)" )),
				("draft", Bool( "Fast rough figures" )), ("finish", Bool( "Enlarge + gentle detail afterwards" )), ("wait_seconds", Int( "" )) ), "figures" ),
		Tool( "stamp_weapon", "Put a character's REAL weapon into a picture, 1:1 with its reference (never redrawn): cut out of the reference, turned/scaled so its hilt and tip land on the given points, then only a thin seam is blended into the light. Use for every picture that shows a character's weapon. View the picture with grid=true first to pick the points. Rotated or mid-slash weapons: tip_scale for angle, swing for a fading slash trail; keep boxes for fingers that wrap the grip.",
			Obj( ("image", Str( "Library id or file" )), ("character", Str( "Whose weapon" )),
				("hilt", Arr( "[x, y] where the grip/pommel end goes, picture pixels", Num( "" ) )), ("tip", Arr( "[x, y] where the tip goes", Num( "" ) )),
				("reference", Str( "Optional weapon picture: ref:N, id or file (default: their full-weapon reference)" )),
				("keep", StrList( "Boxes 'x,y,w,h' that stay on top (fingers around the grip)" )),
				("tip_scale", Num( "Seen at an angle: tip end width vs hilt, 0.5 pointing away .. 1.5 toward the viewer (default 1)" )),
				("swing", Num( "Mid-slash: degrees of fading swing trail, sign = direction it came from (default 0)" )),
				("colour_match", Num( "0 exact reference colours .. 1 tinted by the scene light (default 0.25)" )),
				("swap_ends", Bool( "Hilt and tip guessed the wrong way round" )), ("blend_seam", Bool( "Repaint the thin seam around it (default true)" )),
				("wait_seconds", Int( "" )) ), "image", "character", "hilt", "tip" ),
		Tool( "rework", "kind=vary: a loose redo of a picture. kind=finish: enlarge (Real-ESRGAN) and repaint tile by tile for detail, using the Settings quality (scale/strength override it).",
			Obj( ("image", Str( "" )), ("kind", Str( "vary or finish" )), ("description", Str( "New description (empty keeps the old prompts)" )),
				("strength", Num( "vary: 0.3 .. 0.7; finish: detail strength 0.25 .. 0.5" )), ("scale", Num( "finish: 1.0 .. 4.0 (default: Settings)" )), ("final_size", Int( "finish: final long side in px (wins over scale)" )), ("count", Int( "" )), ("seed", Int( "" )),
				("draft", Bool( "" )), ("use_references", Bool( "" )), ("wait_seconds", Int( "" )) ), "image", "kind" ),
		Tool( "job_status", "Check a running job; waits up to wait_seconds and returns the pictures when done.",
			Obj( ("job", Str( "Job id" )), ("wait_seconds", Int( "Default 55" )), ("cancel", Bool( "Stop the job" )) ), "job" ),
		Tool( "sketch_guide", "Draw a guide picture for create: kind=scribble (white lines of the layout: shapes as in fix) or kind=pose (stick figures: joints name -> [x,y]).",
			Obj( ("kind", Str( "scribble or pose" )), ("shape", Str( "card (default), square, portrait, wide" )),
				("shapes", Arr( "Scribble shapes", Obj( ("kind", Str( "" )), ("points", Arr( "", Num( "" ) )), ("width", Num( "" )) ) )),
				("figures", Arr( "Pose figures: {joints: {nose, neck, right_shoulder, right_elbow, right_wrist, left_shoulder, left_elbow, left_wrist, right_hip, right_knee, right_ankle, left_hip, left_knee, left_ankle, right_eye, left_eye, right_ear, left_ear: [x,y]}}", Obj( ("joints", new JsonObject { ["type"] = "object" }) ) )) ), "kind" ),
		Tool( "use_as_card_art", "Crop a picture to the card art window and set it as a card's art in the game folder (old art is backed up). Only when the person asked.",
			Obj( ("image", Str( "" )), ("card", Str( "Card name" )), ("focus_x", Num( "0..1, default 0.5" )), ("focus_y", Num( "0..1, default 0.5" )), ("zoom", Num( "1 = as big as fits" )) ), "image", "card" ),
		Tool( "history", "Recent pictures with their description, characters, seed and notes.", Obj( ("limit", Int( "Default 20" )), ("character", Str( "Only pictures with this character" )) ) ),
		Tool( "make_sheet", "Character sheet pictures: quick plain-background views of one character (front, back, side, face, weapon, outfit), no finishing (about a minute each). Keep good ones with add_reference. Use extra for a change to try, e.g. 'spiked pauldrons'.",
			Obj( ("character", Str( "" )), ("views", StrList( "front, back, side, face, weapon, outfit (default front, back, face)" )), ("count", Int( "Per view, 1-4 (default 1)" )),
				("extra", Str( "Extra words for this sheet" )), ("draft", Bool( "Rough 6-step drafts, for trying a change fast" )), ("from_card_art", Bool( "Start each view from their card art so the real look carries over (default true)" )), ("seed", Int( "" )), ("use_references", Bool( "Default true" )), ("wait_seconds", Int( "" )) ), "character" ),
		Tool( "quality", "Show the quality settings (base size, steps, finishing scale, detail passes...). Give preset (Fast, Standard, High detail, Maximum) and/or fields to change them; they are the person's saved defaults, so change them only when asked.",
			Obj( ("preset", Str( "Fast, Standard, High detail or Maximum" )), ("base_size", Int( "" )), ("steps", Int( "" )), ("cfg", Num( "" )),
				("sampler", Str( "" )), ("scheduler", Str( "" )), ("finish_new", Bool( "" )), ("scale", Num( "" )), ("upscaler", Str( "esrgan or smooth" )),
				("detail_passes", Int( "" )), ("detail_strength", Num( "" )), ("detail_steps", Int( "" )), ("tile_size", Int( "" )), ("tile_overlap", Int( "" )),
				("tile_guide", Bool( "" )), ("tile_guide_strength", Num( "" )), ("attention", Str( "auto, flash or off" )), ("tiled_vae", Bool( "" )),
				("final_size", Int( "Final long side px (1024-3072)" )), ("clean_corners", Bool( "Repaint bottom corners to remove invented signatures" )) ) ),
		Tool( "make_cutin", "Master Duel-style cut-in video (MP4, or WebM with transparency): the cut-out character flies in over the blurred scenery with Mastery speed lines, flash, shake, light sweep, particles and the name. 2.5D, renders on the CPU in under a minute; the character stays exactly as painted. Best from a finished picture.",
			Obj( ("image", Str( "Character picture (library id or file); cut out automatically if needed" )), ("background", Str( "Scenery picture; default = the picture they were cut from; 'none' = Mastery void" )),
				("mastery", Str( "Colours and particles (default: the picture's Mastery)" )), ("title", Str( "Big name text, e.g. the card name" )), ("subtitle", Str( "Small line under it" )),
				("seconds", Num( "1.5-8 (default 3.2)" )), ("height", Int( "720 or 1080 (default)" )), ("from", Str( "left (default) or right" )),
				("intensity", Num( "0 calm .. 1 strong (default 0.8)" )), ("transparent", Bool( "WebM with alpha for overlaying in the game" )), ("wait_seconds", Int( "" )) ), "image" ),
		Tool( "train_characters", "Train ONE character's LoRA on this PC's CPU (hours, private; the person must have asked for that character). Builds the training set from the sheet's reference pictures, paints test pictures (kind training-test, same seeds) at 25/50/75/100% so the person can judge and stop early, continues a stopped run, and installs the LoRA when done. Needs setup_trainer first.",
			Obj( ("characters", StrList( "One name" )), ("steps", Int( "Optional: 800 for a quick pilot (about half the time); default 80 per training picture, 800-1500" )), ("wait_seconds", Int( "" )) ), "characters" ),
		Tool( "setup_trainer", "Download the local LoRA trainer once (uv, Python 3.12, PyTorch CPU, diffusers, peft; about 1.5 GB). Software only; no pictures leave the PC.",
			Obj( ("wait_seconds", Int( "" )) ) ),
		Tool( "remove_background", "Cut the subject out of a picture (transparent PNG, new library picture). A few seconds on the CPU; best on pictures with a plain or contrasting background.",
			Obj( ("image", Str( "Library id or file" )) ), "image" ),
		Tool( "mark", "Mark a picture: favourite, and/or a note on what is right or wrong with it.", Obj( ("image", Str( "" )), ("favourite", Bool( "" )), ("note", Str( "" )) ), "image" ),
	};

	// ------------------------------------------------------------------ dispatch

	public async Task<ToolReply> Call( string name, JsonObject a )
	{
		a ??= new JsonObject();
		try
		{
			return name switch
			{
				"art_status" => Status(),
				"list_characters" => ListCharacters(),
				"read_character" => ReadCharacter( a ),
				"save_character" => SaveCharacter( a ),
				"make_design_sheet" => MakeDesignSheet( a ),
				"add_note" => AddNote( a ),
				"add_reference" => AddReference( a ),
				"list_cards" => ListCards( a ),
				"view" => View( a ),
				"create" => WithLimits( await StartAndWait( a, "create: " + S( a, "description" ), ( p, c ) => _studio.Create( CreateFrom( a ), p, c ) ), S( a, "description" ) ),
				"fix" => await StartAndWait( a, "fix: " + S( a, "description" ), ( p, c ) => _studio.Fix( FixFrom( a ), p, c ) ),
				"compose_scene" => await StartAndWait( a, "scene: " + string.Join( ", ", (a["figures"] as JsonArray ?? new()).OfType<JsonObject>().Select( f => S( f, "character" ) ) ), ( p, c ) => _studio.Compose( ComposeFrom( a ), p, c ) ),
				"stamp_weapon" => await StartAndWait( a, $"weapon: {S( a, "character" )}", ( p, c ) => _studio.StampWeapon( StampFrom( a ), p, c ) ),
				"rework" => await StartAndWait( a, $"{S( a, "kind" )}: {S( a, "image" )}", ( p, c ) => _studio.Rework( ReworkFrom( a ), p, c ) ),
				"job_status" => await JobStatus( a ),
				"sketch_guide" => SketchGuide( a ),
				"use_as_card_art" => UseAsCardArt( a ),
				"history" => History( a ),
				"mark" => Mark( a ),
				"remove_background" => CutOut( a ),
				"train_characters" => (L( a, "characters" ) ?? new()) is var who && (who.Count != 1 || who[0].Equals( "all", StringComparison.OrdinalIgnoreCase ))
					? ToolReply.Error( "Train one character at a time, and only after the person has judged the last one's test pictures." )
					: await StartAndWait( a, "training: " + who[0], ( p, c ) => _studio.TrainCharacters( who, p, c, N( a, "steps" ) is double st ? (int)st : null ) ),
				"setup_trainer" => await StartAndWait( a, "setting up the trainer", async ( p, c ) =>
				{
					var r = new StudioResult();
					var lines = new Progress<string>( line => p?.Report( new EngineProgress { Stage = line, Overall = -1 } ) );
					await Training.LocalTrainer.Install( _studio.Home, lines, c );
					r.Warnings.Add( "Trainer ready." );
					return r;
				} ),
				"make_cutin" => await StartAndWait( a, "cut-in: " + S( a, "image" ), ( p, c ) => _studio.MakeCutIn( new CutInRequest
				{
					Image = ResolvePicture( S( a, "image" ) ),
					Background = S( a, "background" ) is { Length: > 0 } bg ? (bg.Equals( "none", StringComparison.OrdinalIgnoreCase ) ? "none" : ResolvePicture( bg )) : null,
					Mastery = S( a, "mastery" ),
					Title = S( a, "title" ),
					Subtitle = S( a, "subtitle" ),
					Seconds = N( a, "seconds" ) ?? 3.2,
					Height = (int)(N( a, "height" ) ?? 1080),
					From = S( a, "from" ) is { Length: > 0 } f ? f : "left",
					Intensity = N( a, "intensity" ) ?? 0.8,
					Transparent = B( a, "transparent" ) ?? false,
					By = "Claude",
				}, p, c ) ),
				"quality" => QualityTool( a ),
				"make_sheet" => await StartAndWait( a, "sheet: " + S( a, "character" ), ( p, c ) => _studio.MakeSheet( new SheetRequest
				{
					Character = S( a, "character" ),
					Views = L( a, "views" ) ?? new() { "front", "back", "face" },
					Count = (int)(N( a, "count" ) ?? 1),
					Extra = S( a, "extra" ),
					Draft = B( a, "draft" ) ?? false,
					FromCardArt = B( a, "from_card_art" ) ?? true,
					Seed = N( a, "seed" ) is double sd ? (long)sd : null,
					UseReferences = B( a, "use_references" ) ?? true,
					By = "Claude",
				}, p, c ) ),
				_ => ToolReply.Error( "Unknown tool " + name ),
			};
		}
		catch ( Exception e )
		{
			Home.Log( $"tool {name} failed: {e}" );
			return ToolReply.Error( e.Message );
		}
	}

	// ------------------------------------------------------------------ tools

	ToolReply Status()
	{
		var r = new ToolReply();
		var settings = ArtSettings.Load( Home );
		r.Line( $"Art Maker folder: {Home.Root}" );
		r.Line( EngineSetup.IsInstalled( Home ) ? $"Engine: installed ({EngineSetup.InstalledTag( Home )})" : "Engine: NOT installed (Setup tab in the CS Art Maker window)" );
		foreach ( var m in ModelCatalog.All )
			r.Line( $"Model {m.Name}: {(ModelCatalog.IsInstalled( Home, m.Id ) ? "installed" : "not installed")}" );
		var game = _studio.Game();
		r.Line( game is null ? "Game folder: not found" : $"Game folder: {game.Folder}" );
		r.Line( settings.LastSecondsPerImage > 0 ? $"Last speed: {settings.LastSecondsPerImage:0} s per 704x488 28-step image" : "Last speed: not measured yet" );
		var q = _studio.Quality();
		r.Line( $"Art model: {q.ArtModel}" + (q.ArtModel == "nano"
			? (NanoBanana.HasKey( Home ) ? $" (Nano Banana online via Google: {q.NanoModel}, {q.NanoSize}; key saved; create/fix/make_sheet send the house rules + sheet words + up to 14 refs; likeness check {(q.NanoCheck ? $"on ({q.NanoCheckModel}, pass {q.NanoPassScore}, up to {q.NanoRetries} repaints)" : "off")}; no finish pass, no face stamp. {NanoSpend.Summary( Home, q )})" : " (Nano Banana chosen but NO Google key saved: painting locally)")
			: "") );
		r.Line( "Quality: " + Summary( q, settings.LastSecondsPerImage ) );
		foreach ( var j in _jobs.All.Where( j => j.State == "running" ) )
			r.Line( $"Running {j.Id}: {j.What} ({Describe( j.Progress )})" );
		r.Line( "" );
		r.Line( "App limits (always on; tell the user when a request runs into one):" );
		r.Line( Limits.Describe() );
		r.Line( "" );
		r.Line( Instructions );
		return r;
	}

	ToolReply ListCharacters()
	{
		var r = new ToolReply();
		var all = _studio.Characters.All();
		if ( all.Count == 0 )
			return r.Line( "No character sheets yet." );
		foreach ( var c in all )
			r.Line( $"- {c.Name} ({c.Mastery}); aliases: {string.Join( ", ", c.Aliases )}; refs: {c.Refs.Count}; notes: {c.Notes.Count( n => n.Active )}" );
		return r;
	}

	CharacterSheet Need( string name ) =>
		_studio.Characters.Find( name ) ?? throw new ArgumentException( $"No character sheet for \"{name}\". Use save_character to make one." );

	ToolReply ReadCharacter( JsonObject a )
	{
		var c = Need( S( a, "name" ) );
		if ( c.Refs.Count == 0 )
			_studio.AddCardRefs( c );
		c = Need( c.Id );
		var r = new ToolReply();
		r.Line( $"# {c.Name}" );
		r.Line( $"Aliases: {string.Join( ", ", c.Aliases )}" );
		r.Line( $"Cards: {string.Join( ", ", c.Cards )}" );
		r.Line( $"Mastery: {c.Mastery}" );
		r.Line( $"About: {c.About}" );
		r.Line( $"Look: {c.Look}" );
		r.Line( "Must:" );
		foreach ( var m in c.Must )
			r.Line( "  - " + m );
		r.Line( "Never:" );
		foreach ( var m in c.Never )
			r.Line( "  - " + m );
		r.Line( "Design locks (auto = from the look; type a lock for a part to replace it):" );
		foreach ( var l in DesignLocks.Effective( c ) )
			r.Line( $"- {(l.Auto ? "[auto] " : "")}{DesignLocks.ToLine( l )}" );
		if ( DesignLocks.WeaponOnlyColours( c ) is { Count: > 0 } bleed )
			r.Line( $"Weapon-only colours (kept off armour/body; out of the picture without the weapon): {string.Join( ", ", bleed )}" );
		r.Line( "Notes (corrections, oldest first):" );
		foreach ( var n in c.Notes.Where( n => n.Active ) )
			r.Line( $"  - {n.When:yyyy-MM-dd} {n.From}: {n.Text}" + (n.AddWords.Length > 0 ? $" [+ {n.AddWords}]" : "") + (n.AvoidWords.Length > 0 ? $" [avoid {n.AvoidWords}]" : "") );
		if ( c.Combines.Count > 0 )
			r.Line( $"Combines: {string.Join( " + ", c.Combines )}" );
		r.Line( !string.IsNullOrWhiteSpace( c.Lora ) && File.Exists( c.Lora ) ? $"Trained LoRA: yes (trigger {c.LoraTrigger}, weight {c.LoraWeight})" : "Trained LoRA: not yet (train it on the Characters tab; until then the look comes from references only)" );
		r.Line( $"Design status: {c.Status}" );
		if ( c.Parts.Count > 0 )
		{
			r.Line( "Design parts:" );
			foreach ( var p in c.Parts )
				r.Line( $"  - {p.Name} ({p.Group}): {string.Join( "; ", p.Notes )}" + (p.Picture.Length > 0 ? $" [picture: {p.Picture}]" : "") );
		}
		if ( c.Palette.Count > 0 )
			r.Line( "Palette: " + string.Join( ", ", c.Palette.Select( x => $"{x.Name} {x.Hex}" ) ) );
		r.Line( $"Reference strength: {c.RefStrength}" );
		r.Line( "References:" );
		for ( var i = 0; i < c.Refs.Count; i++ )
			r.Line( $"  ref:{c.Id}/{i + 1} {c.Refs[i].Shows}{(c.Refs[i].UseAsReference ? " (used automatically)" : "")}" );
		if ( B( a, "show_refs" ) == true )
		{
			foreach ( var x in c.Refs )
			{
				var path = _studio.Characters.RefPath( c, x );
				if ( File.Exists( path ) )
					AddImage( r, Pictures.Load( path ), 512 );
			}
		}
		return r;
	}

	ToolReply SaveCharacter( JsonObject a )
	{
		var name = S( a, "name" );
		var c = _studio.Characters.Find( name ) ?? new CharacterSheet { Name = name, Id = CharacterSheet.Slug( name ) };
		var isNew = c.Refs.Count == 0 && !File.Exists( Path.Combine( Home.Characters, c.Id, "sheet.json" ) );
		if ( L( a, "aliases" ) is { } aliases ) c.Aliases = aliases;
		if ( L( a, "cards" ) is { } cards ) c.Cards = cards;
		if ( a["mastery"] is not null ) c.Mastery = S( a, "mastery" );
		if ( a["about"] is not null ) c.About = S( a, "about" );
		if ( a["look"] is not null ) c.Look = S( a, "look" );
		if ( L( a, "must" ) is { } must ) c.Must = must;
		if ( L( a, "never" ) is { } never ) c.Never = never;
		if ( L( a, "combines" ) is { } combines ) c.Combines = combines;
		if ( N( a, "ref_strength" ) is double rs ) c.RefStrength = Math.Clamp( rs, 0.1, 1.0 );
		if ( a["parts"] is JsonArray parts )
			c.Parts = parts.OfType<JsonObject>().Select( x => new DesignPart { Name = S( x, "name" ), Group = S( x, "group" ) is { Length: > 0 } g ? g.ToLowerInvariant() : "armour", Notes = L( x, "notes" ) ?? new(), Picture = S( x, "picture" ) } ).ToList();
		if ( a["palette"] is JsonArray palette )
			c.Palette = palette.OfType<JsonObject>().Select( x => new Swatch { Name = S( x, "name" ), Hex = S( x, "hex" ).Trim().ToUpperInvariant() } ).Where( x => DesignSheet.Parse( x.Hex ) is not null ).ToList();
		if ( a["locks"] is JsonArray locks )
			c.Locks = locks.OfType<JsonObject>().Select( x => new DesignLock { Part = S( x, "part" ), Keep = S( x, "keep" ), Avoid = L( x, "avoid" ) ?? new() } ).Where( x => x.Part.Length > 0 ).ToList();
		if ( a["status"] is not null ) c.Status = S( a, "status" ) is { Length: > 0 } st ? st : "Draft";
		if ( a["card_crops"] is JsonArray crops )
			c.CardCrops = crops.OfType<JsonObject>().Select( x => new CardCrop { Card = S( x, "card" ), Box = S( x, "box" ), Shows = S( x, "shows" ), UseAsReference = B( x, "use_as_reference" ) ?? true } ).ToList();
		_studio.Characters.Save( c );
		var added = _studio.AddCardRefs( c );
		return new ToolReply().Line( $"{(isNew ? "Made" : "Saved")} {c.Name} ({c.Id}); {added} card art references added." );
	}

	ToolReply MakeDesignSheet( JsonObject a )
	{
		var c = Need( S( a, "character" ) );
		var record = _studio.MakeDesignSheet( c.Name, "Claude" );
		var r = new ToolReply().Line( $"Design sheet {record.Id} for {c.Name} ({c.Parts.Count} parts, {c.Palette.Count} colours, status {c.Status}): {_studio.Library.Resolve( record.Id )}" );
		AddImage( r, Pictures.Load( _studio.Library.Resolve( record.Id ) ), 1100 );
		return r;
	}

	ToolReply AddNote( JsonObject a )
	{
		var who = S( a, "character" );
		var note = new Note { From = string.IsNullOrWhiteSpace( S( a, "from" ) ) ? "Niduus" : S( a, "from" ), Text = S( a, "text" ), AddWords = S( a, "add_words" ), AvoidWords = S( a, "avoid_words" ) };
		if ( string.IsNullOrWhiteSpace( who ) || who.Equals( "all", StringComparison.OrdinalIgnoreCase ) )
		{
			var rules = StyleRules.Load( Home );
			rules.Notes.Add( note );
			rules.Save( Home );
			return new ToolReply().Line( "Kept as a rule for every picture." );
		}
		var c = Need( who );
		_studio.Characters.AddNote( c, note );
		return new ToolReply().Line( $"Kept on {c.Name}'s sheet ({c.Notes.Count} notes)." );
	}

	ToolReply AddReference( JsonObject a )
	{
		var c = Need( S( a, "character" ) );
		var path = ResolvePicture( S( a, "image" ) );
		var entry = _studio.Characters.AddRef( c, path, ParseBox( S( a, "box" ) ), S( a, "shows" ), B( a, "use_as_reference" ) ?? true );
		var r = new ToolReply().Line( $"Added ref:{c.Id}/{c.Refs.Count} \"{entry.Shows}\" to {c.Name}." );
		AddImage( r, Pictures.Load( _studio.Characters.RefPath( c, entry ) ), 384 );
		return r;
	}

	ToolReply ListCards( JsonObject a )
	{
		var game = _studio.Game() ?? throw new InvalidOperationException( "The game folder was not found." );
		var search = S( a, "search" );
		var r = new ToolReply();
		var cards = game.All().Where( c => search.Length == 0 || c.Name.Contains( search, StringComparison.OrdinalIgnoreCase ) ).Take( 200 ).ToList();
		foreach ( var c in cards )
			r.Line( $"- {c.Name} ({c.Mastery}){(game.ArtPath( c ) is null ? " [no art]" : "")}" );
		return r.Line( $"{cards.Count} cards." );
	}

	ToolReply View( JsonObject a )
	{
		var path = ResolvePicture( S( a, "image" ) );
		using var full = Pictures.Load( path );
		var r = new ToolReply().Line( $"{path} ({full.Width} x {full.Height} px)" );
		var record = _studio.Library.Get( S( a, "image" ) );
		if ( record is not null )
			r.Line( $"{record.Kind} by {record.By}: {record.Description} | characters: {string.Join( ", ", record.Characters )} | seed {record.Seed}" );
		var box = ParseBox( S( a, "box" ) );
		using var part = box is Box b ? Pictures.Crop( full, b ) : full.Copy();
		var max = (int)(N( a, "max_size" ) ?? 900);
		using var fitted = Pictures.Fit( part, Math.Clamp( max, 128, 1400 ) );
		if ( B( a, "grid" ) == true )
		{
			var scale = (double)fitted.Width / part.Width;
			var spacing = part.Width > 900 ? 128 : part.Width > 400 ? 64 : 32;
			using var grid = Pictures.WithGrid( fitted, spacing, scale );
			if ( box is Box bb )
				r.Line( $"Grid labels are relative to the box; add {bb.X},{bb.Y} for picture pixels." );
			AddImage( r, grid, max );
		}
		else
		{
			AddImage( r, fitted, max );
		}
		return r;
	}

	/// <summary>Adds which app limits the description ran into (so Claude can tell the user what changed).</summary>
	ToolReply WithLimits( ToolReply reply, string description )
	{
		var notices = Limits.Notices( description, PromptBuilder.Mentioned( description ?? "", _studio.Characters.All() ).ToList() );
		foreach ( var n in notices )
			reply.Line( "App limit: " + n );
		return reply;
	}

	async Task<ToolReply> StartAndWait( JsonObject a, string what, Func<IProgress<EngineProgress>, CancellationToken, Task<StudioResult>> work )
	{
		if ( !EngineSetup.IsInstalled( Home ) )
			return ToolReply.Error( "The engine is not installed yet: open CS Art Maker > Setup." );
		var job = _jobs.Start( what, work );
		return await Report( job, (int)(N( a, "wait_seconds" ) ?? 55) );
	}

	async Task<ToolReply> JobStatus( JsonObject a )
	{
		var job = _jobs.Get( S( a, "job" ) ) ?? throw new ArgumentException( "No such job (jobs are kept while this helper runs)." );
		if ( B( a, "cancel" ) == true )
			job.Cancel.Cancel();
		return await Report( job, (int)(N( a, "wait_seconds" ) ?? 55) );
	}

	async Task<ToolReply> Report( ArtJob job, int waitSeconds )
	{
		await Task.WhenAny( job.Task, Task.Delay( TimeSpan.FromSeconds( Math.Clamp( waitSeconds, 0, 110 ) ) ) );
		var r = new ToolReply();
		switch ( job.State )
		{
			case "running":
			case "starting":
				var s = ArtSettings.Load( Home ).LastSecondsPerImage;
				return r.Line( $"{job.Id} is still running ({Describe( job.Progress )}, {(DateTime.Now - job.Started).TotalSeconds:0} s so far" +
					(s > 0 ? $", about {s:0} s per image here" : "") + "). Call job_status again." );
			case "failed":
				return ToolReply.Error( $"{job.Id} failed: {job.Task.Exception?.GetBaseException().Message}" );
			case "cancelled":
				return r.Line( $"{job.Id} was cancelled." );
		}
		var result = job.Task.Result;
		r.Line( $"{job.Id} done in {result.Took.TotalSeconds:0} s." );
		foreach ( var w in result.Warnings )
			r.Line( "Note: " + w );
		r.Line( "Prompt: " + result.Prompt );
		r.Line( "Avoid: " + result.NegativePrompt );
		foreach ( var rec in result.Records )
		{
			r.Line( $"- {rec.Id} ({rec.Width}x{rec.Height}, seed {rec.Seed}, {rec.Kind}{(rec.Area.Length > 0 ? ", area " + rec.Area : "")})" );
			if ( !string.IsNullOrWhiteSpace( rec.Video ) )
				r.Line( $"  video: {rec.Video} (the picture below is its poster frame)" );
			AddImage( r, Pictures.Load( _studio.Library.PngPath( rec ) ), 768 );
		}
		return r;
	}

	ToolReply SketchGuide( JsonObject a )
	{
		var (w, h) = Pictures.SizeFor( S( a, "shape" ) );
		var kind = S( a, "kind" ).ToLowerInvariant();
		SKBitmap picture;
		if ( kind == "pose" )
		{
			var figures = (a["figures"] as JsonArray ?? new()).OfType<JsonObject>().Select( f => new PoseFigure
			{
				Joints = (f["joints"] as JsonObject ?? new()).Where( kv => kv.Value is JsonArray { Count: >= 2 } )
					.ToDictionary( kv => kv.Key, kv => ((JsonArray)kv.Value!).Select( v => v!.GetValue<double>() ).ToArray() ),
			} ).ToList();
			picture = Drawings.Pose( w, h, figures );
		}
		else
		{
			picture = Drawings.Scribble( w, h, Shapes( a["shapes"] as JsonArray ) );
		}
		using ( picture )
		{
			var path = _studio.SaveInput( picture, kind == "pose" ? "pose" : "sketch" );
			var r = new ToolReply().Line( $"Guide saved: {path} ({w} x {h}). Pass it as guide_image with guide={(kind == "pose" ? "pose" : "scribble")} (and the same shape)." );
			AddImage( r, picture, 704 );
			return r;
		}
	}

	ToolReply UseAsCardArt( JsonObject a )
	{
		var (relative, card) = _studio.UseAsCardArt( S( a, "image" ), S( a, "card" ), N( a, "focus_x" ) ?? 0.5, N( a, "focus_y" ) ?? 0.5, N( a, "zoom" ) ?? 1.0 );
		var game = _studio.Game();
		var r = new ToolReply().Line( $"{card.Name} now uses {relative} (old art backed up in {Home.Backups}). The game picks it up after its asset refresh." );
		var path = Path.Combine( game.Assets, relative.Replace( '/', Path.DirectorySeparatorChar ) );
		AddImage( r, Pictures.Load( path ), 512 );
		return r;
	}

	ToolReply History( JsonObject a )
	{
		var who = S( a, "character" );
		var list = _studio.Library.List( 500 )
			.Where( x => who.Length == 0 || x.Characters.Any( c => c.Contains( who, StringComparison.OrdinalIgnoreCase ) ) )
			.Take( (int)(N( a, "limit" ) ?? 20) ).ToList();
		var r = new ToolReply();
		foreach ( var x in list )
			r.Line( $"- {x.Id} {x.Kind}{(x.Favourite ? " *" : "")} by {x.By}: {x.Description} | {string.Join( ", ", x.Characters )} | seed {x.Seed}{(x.Note.Length > 0 ? " | note: " + x.Note : "")}{(x.UsedOn.Count > 0 ? " | used on " + string.Join( ", ", x.UsedOn ) : "")}" );
		return r.Line( $"{list.Count} pictures." );
	}

	ToolReply CutOut( JsonObject a )
	{
		var record = _studio.RemoveBackground( ResolvePicture( S( a, "image" ) ), "Claude" );
		var r = new ToolReply().Line( $"Cut out: {record.Id} ({record.Width} x {record.Height}, transparent) in {record.Seconds:0.#} s." );
		using var pic = Pictures.Load( _studio.Library.PngPath( record ) );
		using var fitted = Pictures.Fit( pic, 700 );
		AddImage( r, fitted, 700 );
		return r;
	}

	ToolReply Mark( JsonObject a )
	{
		var rec = _studio.Library.Get( S( a, "image" ) ) ?? throw new ArgumentException( "Not a library picture." );
		if ( B( a, "favourite" ) is bool f ) rec.Favourite = f;
		if ( a["note"] is not null ) rec.Note = S( a, "note" );
		_studio.Library.Save( rec );
		return new ToolReply().Line( "Marked." );
	}

	// ------------------------------------------------------------------ quality

	static string Summary( QualitySettings q, double speed )
	{
		var (w, h) = q.SizeFor( "card" );
		var finish = q.FinishNew
			? $"finished x{q.Scale:0.##} -> {(int)(w * q.Scale)}x{(int)(h * q.Scale)} ({q.Upscaler}, {q.DetailPasses} detail pass(es) at {q.DetailStrength:0.##}, tiles {q.TileSize}/{q.TileOverlap}{(q.TileGuide ? ", tile guide" : "")})"
			: "not finished automatically";
		return $"{q.Name}: first picture {w}x{h}, {q.Steps} steps, cfg {q.Cfg:0.#}, {q.Sampler}/{q.Scheduler}; {finish}; attention {q.Attention}; about {q.EstimateSeconds( speed ) / 60:0.#} min per picture";
	}

	ToolReply QualityTool( JsonObject a )
	{
		var settings = ArtSettings.Load( Home );
		var q = (settings.Quality ?? new QualitySettings()).Copy();
		var changed = false;
		if ( !string.IsNullOrWhiteSpace( S( a, "preset" ) ) )
		{
			var name = QualitySettings.Presets.FirstOrDefault( p => p.Equals( S( a, "preset" ).Trim(), StringComparison.OrdinalIgnoreCase ) );
			if ( name is null || name == QualitySettings.Custom )
				return ToolReply.Error( "Presets: Fast, Standard, High detail, Maximum." );
			q = QualitySettings.Preset( name );
			changed = true;
		}
		void SetI( string key, Action<int> set ) { if ( N( a, key ) is double v ) { set( (int)v ); changed = true; q.Name = QualitySettings.Custom; } }
		void SetN( string key, Action<double> set ) { if ( N( a, key ) is double v ) { set( v ); changed = true; q.Name = QualitySettings.Custom; } }
		void SetB( string key, Action<bool> set ) { if ( B( a, key ) is bool v ) { set( v ); changed = true; q.Name = QualitySettings.Custom; } }
		void SetS( string key, Action<string> set ) { if ( !string.IsNullOrWhiteSpace( S( a, key ) ) ) { set( S( a, key ).Trim() ); changed = true; q.Name = QualitySettings.Custom; } }
		SetI( "base_size", v => q.BaseSize = v );
		SetI( "steps", v => q.Steps = v );
		SetN( "cfg", v => q.Cfg = v );
		SetS( "sampler", v => q.Sampler = v );
		SetS( "scheduler", v => q.Scheduler = v );
		SetB( "finish_new", v => q.FinishNew = v );
		SetN( "scale", v => q.Scale = v );
		SetS( "upscaler", v => q.Upscaler = v.ToLowerInvariant() );
		SetI( "detail_passes", v => q.DetailPasses = v );
		SetN( "detail_strength", v => q.DetailStrength = v );
		SetI( "detail_steps", v => q.DetailSteps = v );
		SetI( "tile_size", v => q.TileSize = v );
		SetI( "tile_overlap", v => q.TileOverlap = v );
		SetB( "tile_guide", v => q.TileGuide = v );
		SetN( "tile_guide_strength", v => q.TileGuideStrength = v );
		SetS( "attention", v => q.Attention = v.ToLowerInvariant() );
		SetB( "tiled_vae", v => q.TiledVae = v );
		SetI( "final_size", v => q.FinalSize = v );
		SetB( "clean_corners", v => q.CleanCorners = v );
		if ( N( a, "scale" ) is not null && N( a, "final_size" ) is null )
			q.FinalSize = 0;
		if ( changed )
		{
			settings.Quality = q.Clamped();
			settings.Save( Home );
		}
		return new ToolReply().Line( (changed ? "Saved. " : "") + Summary( settings.Quality.Clamped(), settings.LastSecondsPerImage ) );
	}

	// ------------------------------------------------------------------ request mapping

	CreateRequest CreateFrom( JsonObject a ) => new()
	{
		Description = S( a, "description" ),
		Mastery = S( a, "mastery" ),
		Characters = L( a, "characters" ),
		Shape = string.IsNullOrWhiteSpace( S( a, "shape" ) ) ? "card" : S( a, "shape" ),
		Count = (int)(N( a, "count" ) ?? 2),
		Seed = N( a, "seed" ) is double sd ? (long)sd : null,
		Draft = B( a, "draft" ) ?? false,
		StartFrom = NullIfEmpty( ResolveOrEmpty( S( a, "start_from" ) ) ),
		Strength = N( a, "strength" ) ?? 0.6,
		Guide = ParseGuide( S( a, "guide" ) ),
		GuideImage = NullIfEmpty( ResolveOrEmpty( S( a, "guide_image" ) ) ),
		GuideStrength = N( a, "guide_strength" ) ?? 0.85,
		UseReferences = B( a, "use_references" ) ?? true,
		ReferenceStrength = N( a, "reference_strength" ),
		ExtraReferences = (L( a, "extra_references" ) ?? new()).Select( ResolvePicture ).ToList(),
		Avoid = S( a, "avoid" ),
		Finish = B( a, "finish" ),
		FinalSize = N( a, "final_size" ) is double fsz ? (int)fsz : null,
		NoBackground = B( a, "no_background" ) ?? false,
		By = "Claude",
	};

	FixRequest FixFrom( JsonObject a ) => new()
	{
		Image = ResolvePicture( S( a, "image" ) ),
		Area = Shapes( a["area"] as JsonArray ),
		Description = S( a, "description" ),
		Characters = L( a, "characters" ),
		Mastery = S( a, "mastery" ),
		Strength = N( a, "strength" ) ?? 0.55,
		Count = (int)(N( a, "count" ) ?? 2),
		Seed = N( a, "seed" ) is double sd ? (long)sd : null,
		Draft = B( a, "draft" ) ?? false,
		UseReferences = B( a, "use_references" ) ?? true,
		ReferenceStrength = N( a, "reference_strength" ),
		ExtraReferences = (L( a, "extra_references" ) ?? new()).Select( ResolvePicture ).ToList(),
		Avoid = S( a, "avoid" ),
		Padding = (int)(N( a, "padding" ) ?? 64),
		By = "Claude",
	};

	ComposeRequest ComposeFrom( JsonObject a ) => new()
	{
		Background = S( a, "background" ) is { Length: > 0 } bg ? ResolvePicture( bg ) : null,
		BackgroundDescription = S( a, "background_description" ),
		Mastery = S( a, "mastery" ),
		Shape = S( a, "shape" ) is { Length: > 0 } sh ? sh : "card",
		Figures = (a["figures"] as JsonArray ?? new()).OfType<JsonObject>().Select( f => new ComposeFigure
		{
			Character = S( f, "character" ),
			Description = S( f, "description" ) is { Length: > 0 } d ? d : "standing",
			Picture = S( f, "picture" ) is { Length: > 0 } pic ? ResolvePicture( pic ) : null,
			X = N( f, "x" ) ?? 0.5,
			Y = N( f, "y" ) ?? 0.95,
			Height = N( f, "height" ) ?? 0.8,
			Flip = B( f, "flip" ) ?? false,
			Layer = (int)(N( f, "layer" ) ?? 0),
			Seed = N( f, "seed" ) is double sd ? (long)sd : null,
		} ).ToList(),
		LightMatch = N( a, "light_match" ) ?? 0.3,
		Shadows = B( a, "shadows" ) ?? true,
		BlendEdges = B( a, "blend_edges" ) ?? true,
		Draft = B( a, "draft" ) ?? false,
		Finish = B( a, "finish" ),
		By = "Claude",
	};

	StampRequest StampFrom( JsonObject a ) => new()
	{
		Image = ResolvePicture( S( a, "image" ) ),
		Character = S( a, "character" ),
		Reference = S( a, "reference" ) is { Length: > 0 } rf && !rf.StartsWith( "ref:", StringComparison.OrdinalIgnoreCase ) ? ResolvePicture( rf ) : S( a, "reference" ),
		Hilt = Point( a["hilt"] as JsonArray, "hilt" ),
		Tip = Point( a["tip"] as JsonArray, "tip" ),
		Keep = (L( a, "keep" ) ?? new()).Select( ParseBox ).Where( b => b is not null ).Select( b => b!.Value ).ToList(),
		TipScale = N( a, "tip_scale" ) ?? 1,
		Swing = N( a, "swing" ) ?? 0,
		ColourMatch = N( a, "colour_match" ) ?? 0.25,
		SwapEnds = B( a, "swap_ends" ) ?? false,
		BlendSeam = B( a, "blend_seam" ) ?? true,
		By = "Claude",
	};

	static SKPoint Point( JsonArray arr, string what )
	{
		var v = (arr ?? new()).Select( x => x!.GetValue<double>() ).ToList();
		if ( v.Count != 2 )
			throw new ArgumentException( $"{what} must be [x, y]." );
		return new SKPoint( (float)v[0], (float)v[1] );
	}

	ReworkRequest ReworkFrom( JsonObject a ) => new()
	{
		Image = ResolvePicture( S( a, "image" ) ),
		Kind = S( a, "kind" ),
		Description = S( a, "description" ),
		Strength = N( a, "strength" ) ?? 0.45,
		DetailStrength = S( a, "kind" ) == "finish" ? N( a, "strength" ) : null,
		Scale = N( a, "scale" ),
		FinalSize = N( a, "final_size" ) is double fsz ? (int)fsz : null,
		Count = (int)(N( a, "count" ) ?? 1),
		Seed = N( a, "seed" ) is double sd ? (long)sd : null,
		Draft = B( a, "draft" ) ?? false,
		UseReferences = B( a, "use_references" ) ?? false,
		By = "Claude",
	};

	static GuideKind ParseGuide( string s ) => (s ?? "").ToLowerInvariant() switch
	{
		"pose" or "openpose" => GuideKind.Pose,
		"scribble" or "sketch" => GuideKind.Scribble,
		"canny" or "outline" or "outlines" => GuideKind.Canny,
		_ => GuideKind.None,
	};

	static List<Shape> Shapes( JsonArray arr ) => (arr ?? new()).OfType<JsonObject>().Select( x => new Shape
	{
		Kind = S( x, "kind" ),
		Points = (x["points"] as JsonArray ?? new()).Select( v => v!.GetValue<double>() ).ToList(),
		Width = N( x, "width" ) ?? 12,
		Erase = B( x, "erase" ) ?? false,
	} ).ToList();

	/// <summary>A picture from: library id, file path, card:&lt;name&gt;, ref:&lt;character&gt;/&lt;n&gt;.</summary>
	string ResolvePicture( string key )
	{
		if ( string.IsNullOrWhiteSpace( key ) )
			throw new ArgumentException( "No picture given." );
		if ( key.StartsWith( "card:", StringComparison.OrdinalIgnoreCase ) )
		{
			var game = _studio.Game() ?? throw new InvalidOperationException( "The game folder was not found." );
			var card = game.Find( game.All(), key[5..].Trim() ) ?? throw new ArgumentException( $"No card called \"{key[5..]}\"." );
			return game.ArtPath( card ) ?? throw new ArgumentException( $"{card.Name} has no art." );
		}
		if ( key.StartsWith( "ref:", StringComparison.OrdinalIgnoreCase ) )
		{
			var parts = key[4..].Split( '/' );
			var c = Need( parts[0] );
			var n = parts.Length > 1 && int.TryParse( parts[1], out var i ) ? i : 1;
			if ( n < 1 || n > c.Refs.Count )
				throw new ArgumentException( $"{c.Name} has {c.Refs.Count} references." );
			return _studio.Characters.RefPath( c, c.Refs[n - 1] );
		}
		return _studio.Library.Resolve( key );
	}

	string ResolveOrEmpty( string key ) => string.IsNullOrWhiteSpace( key ) ? "" : ResolvePicture( key );

	static Box? ParseBox( string s )
	{
		var p = (s ?? "").Split( new[] { ',', ' ', 'x' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
		return p.Length == 4 && p.All( v => int.TryParse( v, out _ ) ) ? new Box( int.Parse( p[0] ), int.Parse( p[1] ), int.Parse( p[2] ), int.Parse( p[3] ) ) : null;
	}

	static void AddImage( ToolReply r, SKBitmap bitmap, int max )
	{
		using ( bitmap )
		using ( var fitted = Pictures.Fit( bitmap, max ) )
			r.Images.Add( (Pictures.EncodeJpeg( fitted ), "image/jpeg") );
	}

	static string Describe( EngineProgress p ) => ProgressText.Describe( p );

	static string NullIfEmpty( string s ) => string.IsNullOrWhiteSpace( s ) ? null : s;

	// ------------------------------------------------------------------ JSON helpers

	static string S( JsonObject a, string k ) => a?[k] is JsonValue v && v.TryGetValue<string>( out var s ) ? s ?? "" : a?[k] is JsonValue n ? n.ToString() : "";
	static bool? B( JsonObject a, string k ) => a?[k] is JsonValue v && v.TryGetValue<bool>( out var b ) ? b : a?[k] is JsonValue s && s.TryGetValue<string>( out var t ) && bool.TryParse( t, out var p ) ? p : null;
	static double? N( JsonObject a, string k ) => a?[k] is JsonValue v && v.TryGetValue<double>( out var d ) ? d : a?[k] is JsonValue s && s.TryGetValue<string>( out var t ) && double.TryParse( t, System.Globalization.CultureInfo.InvariantCulture, out var p ) ? p : null;
	static List<string> L( JsonObject a, string k ) => a?[k] is JsonArray arr ? arr.Select( x => x?.ToString() ?? "" ).Where( x => x.Length > 0 ).ToList() : a?[k] is JsonValue v && v.TryGetValue<string>( out var one ) && one.Length > 0 ? new List<string> { one } : null;

	static JsonObject Tool( string name, string description, JsonObject schema, params string[] required )
	{
		if ( required.Length > 0 )
			schema["required"] = new JsonArray( required.Select( r => (JsonNode)r ).ToArray() );
		return new JsonObject { ["name"] = name, ["description"] = description, ["inputSchema"] = schema };
	}

	static JsonObject Obj( params (string Name, JsonObject Schema)[] props )
	{
		var p = new JsonObject();
		foreach ( var (n, s) in props )
			p[n] = s;
		return new JsonObject { ["type"] = "object", ["properties"] = p };
	}

	static JsonObject Str( string d ) => new() { ["type"] = "string", ["description"] = d };
	static JsonObject Int( string d ) => new() { ["type"] = "integer", ["description"] = d };
	static JsonObject Num( string d ) => new() { ["type"] = "number", ["description"] = d };
	static JsonObject Bool( string d ) => new() { ["type"] = "boolean", ["description"] = d };
	static JsonObject StrList( string d ) => new() { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = d };
	static JsonObject Arr( string d, JsonObject item ) => new() { ["type"] = "array", ["items"] = item, ["description"] = d };
}
