// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text;
using System.Text.RegularExpressions;
using CsArtMaker.Characters;
using CsArtMaker.Engine;
using CsArtMaker.Imaging;
using CsArtMaker.Library;
using CsArtMaker.Prompting;
using CsArtMaker.Setup;
using SkiaSharp;

namespace CsArtMaker;

/// <summary>Painting through Nano Banana Pro (Google's online image model) when Settings > Art model chooses it.</summary>
public sealed partial class Studio
{
	public const string NanoName = "Nano Banana Pro";

	/// <summary>Turns "(soft oval face:1.2)" prompt weights into plain words for a model that reads sentences.</summary>
	public static string Plain( string text ) =>
		Regex.Replace( Regex.Replace( text ?? "", @"\(([^()]*?):\d+(\.\d+)?\)", "$1" ), @"\s+", " " ).Trim().Trim( ',' ).Trim();

	/// <summary>
	/// Each character's reference pictures for Google, labelled: card-art face first, then the rest of the
	/// sheet's references (card art, design-sheet crops), shared fairly when several characters are in it.
	/// </summary>
	public List<NanoReference> NanoReferences( List<CharacterSheet> cast, List<string> extra )
	{
		var list = new List<NanoReference>();
		var room = NanoBanana.MaxReferences - Math.Min( 4, extra?.Count ?? 0 );
		var each = cast.Count == 0 ? 0 : Math.Max( 1, room / cast.Count );
		foreach ( var c in cast )
		{
			var refs = c.Refs.Where( r => r.UseAsReference )
				.Select( r => (Path: Characters.RefPath( c, r ), r.Shows) )
				.Where( r => File.Exists( r.Path ) )
				// The weapon close-ups stay out when no weapon is in the picture, so it isn't painted back in.
				.Where( r => !c.WeaponHidden || !DesignLocks.WeaponWords.IsMatch( r.Shows ?? "" ) || Regex.IsMatch( r.Shows ?? "", "full|card", RegexOptions.IgnoreCase ) )
				.OrderBy( r => Regex.IsMatch( r.Shows ?? "", "canonical face|face from (the )?card art", RegexOptions.IgnoreCase ) ? 0
					: Regex.IsMatch( r.Shows ?? "", "card art|full body", RegexOptions.IgnoreCase ) ? 1 : 2 )
				.Take( each );
			foreach ( var r in refs )
				list.Add( new NanoReference( r.Path, $"{c.Name}: {(string.IsNullOrWhiteSpace( r.Shows ) ? "reference" : r.Shows)}" ) );
		}
		foreach ( var e in (extra ?? new()).Take( 4 ) )
			list.Add( new NanoReference( Library.Resolve( e ), "extra reference" ) );
		return list.Take( NanoBanana.MaxReferences ).ToList();
	}

	/// <summary>The instructions for Google: scene, each character's locked design, the house rules, the references.</summary>
	public string NanoPrompt( string scene, string mastery, List<CharacterSheet> cast, List<NanoReference> refs, bool noBackground, string avoid, string editing = null )
	{
		var sb = new StringBuilder();
		if ( editing is null )
			sb.AppendLine( "Paint a dark fantasy trading card game illustration: a polished, smooth, high-detail digital painting with dramatic cinematic lighting, rich colour and a clear focal point." );
		else
			sb.AppendLine( "Edit the LAST attached picture. " + editing );
		sb.AppendLine( $"Scene: {scene.Trim()}" );
		var style = MasteryStyles.Get( mastery );
		if ( style is not null && !string.IsNullOrWhiteSpace( style.Words ) && editing is null )
			sb.AppendLine( $"Mood and colour: {Plain( style.Words )}." );
		if ( noBackground )
			sb.AppendLine( "Background: none. Only the figure on a transparent background (if transparency isn't possible, a plain flat light grey backdrop), no scenery, no floor, the whole figure visible, nothing cut off at the edges." );
		foreach ( var c in cast )
		{
			sb.AppendLine();
			sb.AppendLine( $"{c.Name} must look EXACTLY like their reference pictures: the same face, eyes, hair style, hair length and colour, body proportions, armour and outfit, every piece and colour. Do not redesign or simplify anything." );
			if ( !string.IsNullOrWhiteSpace( c.Look ) )
				sb.AppendLine( $"- Look: {Plain( c.Look )}" );
			var (keep, lockAvoid) = DesignLocks.ForPrompt( c, cast.Where( o => o != c ), !c.WeaponHidden );
			foreach ( var k in keep )
				sb.AppendLine( $"- Keep: {Plain( k )}" );
			foreach ( var m in c.Must.Where( m => !string.IsNullOrWhiteSpace( m ) ) )
				sb.AppendLine( $"- Always: {Plain( m )}" );
			foreach ( var n in c.Notes.Where( n => n.Active && !string.IsNullOrWhiteSpace( n.Text ) ).TakeLast( 8 ) )
				sb.AppendLine( $"- Note: {Plain( n.Text )}" );
			var nevers = c.Never.Where( x => !string.IsNullOrWhiteSpace( x ) ).Select( Plain ).ToList();
			if ( !string.IsNullOrWhiteSpace( lockAvoid ) )
				nevers.Add( Plain( lockAvoid ) );
			if ( nevers.Count > 0 )
				sb.AppendLine( $"- Never: {string.Join( "; ", nevers )}" );
			sb.AppendLine( c.WeaponHidden
				? $"- {c.Name} holds NO weapon in this picture: empty hands, no sword or blade anywhere."
				: $"- If {c.Name} holds their weapon it must match the reference exactly (shape, colours, hilt, markings)." );
		}
		sb.AppendLine();
		sb.AppendLine( "Rules: correct human anatomy (two arms, two legs, five fingers per hand); everyone fully clothed; no text, letters, numbers, signatures, watermarks, logos or card frames anywhere in the picture; healthy, muscular dragons." );
		if ( !string.IsNullOrWhiteSpace( avoid ) )
			sb.AppendLine( $"Avoid: {Plain( avoid )}" );
		if ( refs.Count > 0 )
		{
			sb.AppendLine();
			sb.AppendLine( "Attached reference pictures, in order (use them for identity and design only, not for pose or framing):" );
			for ( var i = 0; i < refs.Count; i++ )
				sb.AppendLine( $"{i + 1}. {refs[i].Label}" );
		}
		return sb.ToString().Trim();
	}

	async Task<StudioResult> CreateNano( CreateRequest r, List<CharacterSheet> cast, StudioResult result, IProgress<EngineProgress> progress, CancellationToken cancel )
	{
		var q = Quality();
		// Two to four characters: background alone, then each character alone on a transparent layer with only
		// their own references, then layered (Compose). One shared picture would blend their designs together.
		if ( cast.Count >= 2 && cast.Count <= 4 && string.IsNullOrWhiteSpace( r.StartFrom ) && !r.NoBackground )
			return await LayeredNano( r, cast, result, progress, cancel );
		var (w, h) = q.SizeFor( r.Shape );
		if ( !string.IsNullOrWhiteSpace( r.StartFrom ) )
			(w, h) = KeepShape( Library.Resolve( r.StartFrom ), w, h );
		var refs = NanoReferences( cast, r.ExtraReferences );
		if ( !r.UseReferences )
			refs = refs.Where( x => x.Label == "extra reference" ).ToList();
		var scene = Directions.Rewrite( r.Description, cast );
		var start = string.IsNullOrWhiteSpace( r.StartFrom ) ? null : Library.Resolve( r.StartFrom );
		var prompt = NanoPrompt( scene, r.Mastery, cast, refs, r.NoBackground, r.Avoid,
			start is null ? null : $"Repaint it as described below, keeping its composition and pose{(r.Strength < 0.5 ? " and changing as little as possible" : "")}." );
		var pictures = refs.Select( x => x.Path ).ToList();
		if ( start is not null )
			pictures.Add( start );
		var aspect = NanoBanana.AspectFor( w, h );
		var count = Math.Clamp( r.Count, 1, 4 );
		var started = DateTime.UtcNow;
		for ( var i = 0; i < count; i++ )
		{
			progress?.Report( new EngineProgress { Stage = $"Painting with {NanoName} online" + (count > 1 ? $" ({i + 1} of {count})" : ""), Overall = (double)i / count } );
			var bytes = await NanoBanana.Paint( Home, q.NanoModel, prompt, pictures, aspect, q.NanoSize, cancel, r.NoBackground );
			using var picture = SKBitmap.Decode( bytes ) ?? throw new InvalidOperationException( "Google's picture couldn't be read." );
			var cutByGoogle = r.NoBackground && HasTransparency( picture );
			var record = new ArtRecord
			{
				Kind = start is null ? "create" : "vary",
				Parent = r.StartFrom ?? "",
				By = r.By,
				Description = r.Description,
				Mastery = r.Mastery ?? "",
				Prompt = prompt,
				Seed = 0,
				Strength = start is null ? 0 : r.Strength,
				References = pictures,
				Seconds = Math.Round( (DateTime.UtcNow - started).TotalSeconds / (i + 1), 1 ),
				Note = cutByGoogle ? "transparent background" : "",
			};
			record.Characters.AddRange( cast.Select( c => c.Name ) );
			result.Records.Add( Library.Add( record, picture ) );
		}
		result.Prompt = prompt;
		result.Took = DateTime.UtcNow - started;
		result.Warnings.Add( $"Painted online with {NanoName} ({q.NanoModel}, {q.NanoSize}, {refs.Count} reference picture(s)); Google bills your key per picture." );
		// The text finder repaints with the local engine, which would flatten a transparent figure: those skip it.
		foreach ( var record in result.Records.Where( x => x.Note != "transparent background" ).ToList() )
			await ScrubText( record, progress, cancel, result );
		if ( r.NoBackground )
		{
			// Google's own transparent PNG is kept as it is; a picture that came back with a backdrop is cut out here.
			var painted = result.Records.ToList();
			result.Records.Clear();
			for ( var i = 0; i < painted.Count; i++ )
			{
				if ( painted[i].Note == "transparent background" )
				{
					result.Records.Add( painted[i] );
					continue;
				}
				if ( !ModelCatalog.IsInstalled( Home, ModelCatalog.Cutout ) )
				{
					result.Warnings.Add( "Google sent a backdrop instead of transparency and the Background remover isn't installed (Setup), so this one keeps its backdrop." );
					result.Records.Add( painted[i] );
					continue;
				}
				progress?.Report( new EngineProgress { Stage = $"Removing the background ({i + 1} of {painted.Count})", Overall = 0.99 } );
				result.Records.Add( await Task.Run( () => RemoveBackground( painted[i].Id, r.By ), cancel ) );
			}
		}
		return result;
	}

	/// <summary>
	/// A fix through Google: the whole picture is sent with what the marked area should show; only the marked
	/// area of the answer is blended back, so everything else stays pixel for pixel.
	/// </summary>
	async Task<StudioResult> FixNano( FixRequest r, string sourcePath, SKBitmap source, SKBitmap mask, Box bounds, List<CharacterSheet> cast,
		ArtRecord parent, StudioResult result, IProgress<EngineProgress> progress, CancellationToken cancel )
	{
		var q = Quality();
		var refs = r.UseReferences ? NanoReferences( cast, r.ExtraReferences ) : new List<NanoReference>();
		var where = $"Only change the area from x {bounds.X}-{bounds.X + bounds.Width}, y {bounds.Y}-{bounds.Y + bounds.Height} (of {source.Width}x{source.Height} px); keep everything else exactly as it is, same composition, framing and size.";
		var prompt = NanoPrompt( r.Description, string.IsNullOrWhiteSpace( r.Mastery ) ? parent?.Mastery : r.Mastery, cast, refs, false, r.Avoid, where );
		var pictures = refs.Select( x => x.Path ).Append( sourcePath ).ToList();
		var started = DateTime.UtcNow;
		var count = Math.Clamp( r.Count, 1, 4 );
		for ( var i = 0; i < count; i++ )
		{
			progress?.Report( new EngineProgress { Stage = $"Fixing with {NanoName} online" + (count > 1 ? $" ({i + 1} of {count})" : ""), Overall = (double)i / count } );
			var bytes = await NanoBanana.Paint( Home, q.NanoModel, prompt, pictures, NanoBanana.AspectFor( source.Width, source.Height ), q.NanoSize, cancel );
			using var answer = SKBitmap.Decode( bytes ) ?? throw new InvalidOperationException( "Google's picture couldn't be read." );
			using var back = Pictures.Resize( answer, source.Width, source.Height );
			using var whole = Pictures.KeepOutsideMask( source, back, mask, 4 );
			var record = new ArtRecord
			{
				Kind = "fix",
				Parent = parent?.Id ?? sourcePath,
				By = r.By,
				Description = r.Description,
				Area = bounds.ToString(),
				Mastery = parent?.Mastery ?? "",
				Prompt = prompt,
				References = pictures,
				Seconds = Math.Round( (DateTime.UtcNow - started).TotalSeconds / (i + 1), 1 ),
			};
			record.Characters.AddRange( Names( cast, parent ) );
			result.Records.Add( Library.Add( record, whole ) );
		}
		result.Prompt = prompt;
		result.Took = DateTime.UtcNow - started;
		result.Warnings.Add( $"Fixed online with {NanoName}: only the marked area was taken from Google's picture." );
		await ScrubAll( result, progress, cancel );
		return result;
	}

	/// <summary>One mask holding every figure (brightest wins), for a single online edge blend.</summary>
	static SKBitmap MergeMasks( List<SKBitmap> masks )
	{
		var first = masks[0];
		var merged = new SKBitmap( new SKImageInfo( first.Width, first.Height, SKColorType.Gray8, SKAlphaType.Opaque ) );
		var px = new byte[first.Width * first.Height];
		foreach ( var m in masks )
		{
			var mp = m.GetPixelSpan();
			for ( var i = 0; i < px.Length && i < mp.Length; i++ )
				px[i] = Math.Max( px[i], mp[i] );
		}
		System.Runtime.InteropServices.Marshal.Copy( px, 0, merged.GetPixels(), px.Length );
		return merged;
	}

	/// <summary>
	/// Keeps a group scene's layers as separate files next to it (outputs/day/id-layers/): the background, then each
	/// character as a full-size transparent layer in drawing order, so the scene can be re-layered in any editor.
	/// </summary>
	public string SaveLayers( ArtRecord composed, SKBitmap background, List<(string Name, SKBitmap Cut, SKMatrix Matrix)> figures )
	{
		var folder = Path.Combine( Path.GetDirectoryName( Library.PngPath( composed ) )!, composed.Id + "-layers" );
		Directory.CreateDirectory( folder );
		Pictures.SavePng( background, Path.Combine( folder, "00-background.png" ) );
		for ( var i = 0; i < figures.Count; i++ )
		{
			var (name, cut, matrix) = figures[i];
			using var layer = new SKBitmap( new SKImageInfo( background.Width, background.Height, SKColorType.Rgba8888, SKAlphaType.Premul ) );
			layer.Erase( SKColors.Transparent );
			using ( var canvas = new SKCanvas( layer ) )
			{
				canvas.SetMatrix( matrix );
				using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
				canvas.DrawBitmap( cut, 0, 0, paint );
			}
			var safe = string.Concat( name.Select( c => char.IsLetterOrDigit( c ) ? c : '-' ) ).Trim( '-' ).ToLowerInvariant();
			Pictures.SavePng( layer, Path.Combine( folder, $"{i + 1:00}-{safe}.png" ) );
		}
		composed.Note = $"{composed.Note}; layers in {composed.Id}-layers".TrimStart( ';', ' ' );
		Library.Save( composed );
		return folder;
	}

	/// <summary>A scene's words with every character's name taken out (for the background and each lone figure).</summary>
	static string WithoutNames( string text, IEnumerable<CharacterSheet> cast )
	{
		foreach ( var c in cast )
			foreach ( var n in c.Aliases.Append( c.Name ).Where( n => !string.IsNullOrWhiteSpace( n ) ).OrderByDescending( n => n.Length ) )
				text = Regex.Replace( text, $@"\b{Regex.Escape( n )}('s)?\b", "", RegexOptions.IgnoreCase );
		text = Regex.Replace( text, @"\b(and|with)\s*(,|\band\b)", "$1" );
		return Regex.Replace( text, @"\s+", " " ).Trim( ' ', ',', '.' );
	}

	async Task<StudioResult> LayeredNano( CreateRequest r, List<CharacterSheet> cast, StudioResult result, IProgress<EngineProgress> progress, CancellationToken cancel )
	{
		var scene = WithoutNames( r.Description, cast );
		var figures = cast.Select( ( c, i ) => new ComposeFigure
		{
			Character = c.Name,
			Description = string.IsNullOrWhiteSpace( scene ) ? "standing, full body" : $"{scene}, full body, alone",
			X = (i + 0.5) / cast.Count,
			Y = 0.96,
			Height = cast.Count <= 2 ? 0.82 : 0.74,
			Flip = false,
			Layer = i,
			Seed = r.Seed,
		} ).ToList();
		var composed = await Compose( new ComposeRequest
		{
			BackgroundDescription = string.IsNullOrWhiteSpace( scene ) ? "a dramatic fantasy landscape" : scene,
			Mastery = r.Mastery,
			Shape = r.Shape,
			Figures = figures,
			Draft = r.Draft,
			Finish = false,
			By = r.By,
		}, progress, cancel );
		result.Records.AddRange( composed.Records );
		result.Warnings.AddRange( composed.Warnings );
		result.Took = composed.Took;
		result.Warnings.Add( $"Layered scene: background painted alone, then {string.Join( ", ", cast.Select( c => c.Name ) )} each alone on a transparent layer with only their own references, then placed side by side (adjust places in Group scene). Layers are kept as separate files next to the picture." );
		if ( r.Count > 1 )
			result.Warnings.Add( "Layered scenes make one picture per run." );
		return result;
	}
}
