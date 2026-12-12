// Copyright (c) 2026 Niduus. All rights reserved.
using CsArtMaker.Imaging;
using SkiaSharp;

namespace CsArtMaker.Characters;

/// <summary>
/// Draws a character's design sheet in the house format (the Nyxara5 sheet): title and status, the four turnaround
/// views (front, 3/4, side, back), portrait and eye detail, every armour/body/detail part with its notes, the weapon
/// with its part close-ups, and the colour palette. Pictures come from the sheet's reference pictures, picked by what
/// they show; an empty slot says which picture is still missing, so nothing on the sheet is invented.
/// </summary>
public static class DesignSheet
{
	public const int Width = 1536;
	public const int Height = 1024;

	static readonly SKColor Back = new( 0x0E, 0x0E, 0x10 );
	static readonly SKColor Panel = new( 0x15, 0x15, 0x18 );
	static readonly SKColor Line = new( 0x3A, 0x3A, 0x40 );
	static readonly SKColor Label = new( 0xC8, 0xC4, 0xBC );
	static readonly SKColor Ink = new( 0xB4, 0xB0, 0xA8 );
	static readonly SKColor Faint = new( 0x6A, 0x68, 0x64 );

	public static readonly (string Id, string Label, string[] Words)[] Views =
	{
		("front", "FRONT", new[] { "front" }),
		("q34", "3/4 VIEW", new[] { "three-quarter", "3/4", "three quarter" }),
		("side", "SIDE", new[] { "side view", "side" }),
		("back", "BACK", new[] { "back view", "back" }),
	};

	/// <summary>The reference picture whose Shows best matches the words (null when none).</summary>
	public static CharacterRef FindRef( CharacterSheet sheet, IEnumerable<string> words, Func<string, bool> extra = null )
	{
		foreach ( var word in words )
		{
			var hit = sheet.Refs.FirstOrDefault( r => (r.Shows ?? "").ToLowerInvariant().Contains( word ) && (extra is null || extra( (r.Shows ?? "").ToLowerInvariant() )) );
			if ( hit is not null )
				return hit;
		}
		return null;
	}

	/// <summary>A part's picture: its Picture field ("ref:N", a file name or words), else a ref that names the part.</summary>
	public static CharacterRef PartRef( CharacterSheet sheet, DesignPart part )
	{
		var p = (part.Picture ?? "").Trim();
		if ( p.Length > 0 )
		{
			var tail = p.Contains( '/' ) ? p[(p.LastIndexOf( '/' ) + 1)..] : p.StartsWith( "ref:", StringComparison.OrdinalIgnoreCase ) ? p[4..] : null;
			if ( tail is not null && int.TryParse( tail, out var n ) && n >= 1 && n <= sheet.Refs.Count )
				return sheet.Refs[n - 1];
			var byFile = sheet.Refs.FirstOrDefault( r => r.File.Equals( p, StringComparison.OrdinalIgnoreCase ) );
			if ( byFile is not null )
				return byFile;
			var byWords = FindRef( sheet, new[] { p.ToLowerInvariant() } );
			if ( byWords is not null )
				return byWords;
		}
		var name = (part.Name ?? "").ToLowerInvariant();
		if ( name.Length < 3 )
			return null;
		// The whole name, then its longer words ("dome guard pauldrons" finds "dome guard pauldron up close").
		var words = new[] { name }.Concat( name.Split( ' ', '&', '/', '-', ',' ).Where( w => w.Length >= 5 ).Select( w => w.TrimEnd( 's' ) ) );
		return FindRef( sheet, words, s => !s.Contains( "full body" ) && !s.Contains( "view" ) );
	}

	/// <summary>"Name (group): note; note" per line, the Characters tab's way of writing parts.</summary>
	public static List<DesignPart> ParseParts( string text )
	{
		var parts = new List<DesignPart>();
		foreach ( var raw in (text ?? "").Split( '\n' ) )
		{
			var line = raw.Trim();
			if ( line.Length == 0 )
				continue;
			var colon = line.IndexOf( ':' );
			var head = colon < 0 ? line : line[..colon].Trim();
			var notes = colon < 0 ? "" : line[(colon + 1)..];
			var group = "armour";
			var open = head.LastIndexOf( '(' );
			if ( open > 0 && head.EndsWith( ')' ) )
			{
				group = head[(open + 1)..^1].Trim().ToLowerInvariant();
				head = head[..open].Trim();
			}
			parts.Add( new DesignPart { Name = head, Group = group, Notes = notes.Split( ';' ).Select( n => n.Trim() ).Where( n => n.Length > 0 ).ToList() } );
		}
		return parts;
	}

	public static string WriteParts( IEnumerable<DesignPart> parts ) =>
		string.Join( "\n", parts.Select( p => $"{p.Name}{(p.Group is { Length: > 0 } g && g != "armour" ? $" ({g})" : "")}: {string.Join( "; ", p.Notes )}" ) );

	/// <summary>"Name #RRGGBB" per line (or comma separated).</summary>
	public static List<Swatch> ParsePalette( string text )
	{
		var list = new List<Swatch>();
		foreach ( var raw in (text ?? "").Split( '\n', ',' ) )
		{
			var line = raw.Trim();
			var hash = line.LastIndexOf( '#' );
			if ( hash < 0 || Parse( line[hash..] ) is null )
				continue;
			list.Add( new Swatch { Name = line[..hash].Trim(), Hex = line[hash..].Trim().ToUpperInvariant() } );
		}
		return list;
	}

	public static string WritePalette( IEnumerable<Swatch> palette ) => string.Join( "\n", palette.Select( s => $"{s.Name} {s.Hex}" ) );

	static bool IsWeapon( DesignPart p ) => (p.Group ?? "").Equals( "weapon", StringComparison.OrdinalIgnoreCase );

	public static SKBitmap Render( CharacterSheet sheet, CharacterStore store, SKTypeface title = null )
	{
		var bitmap = new SKBitmap( Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul );
		using var canvas = new SKCanvas( bitmap );
		canvas.Clear( Back );
		var serif = title ?? SKTypeface.FromFamilyName( "Georgia", SKFontStyle.Bold ) ?? SKTypeface.Default;
		var body = SKTypeface.FromFamilyName( "Georgia" ) ?? SKTypeface.Default;
		var accent = AccentOf( sheet );
		var cache = new Dictionary<string, SKBitmap>();
		SKBitmap Picture( CharacterRef r )
		{
			if ( r is null )
				return null;
			var path = store.RefPath( sheet, r );
			if ( cache.TryGetValue( path, out var have ) )
				return have;
			SKBitmap loaded = null;
			try { if ( File.Exists( path ) ) loaded = Pictures.Load( path ); } catch ( Exception ) { }
			cache[path] = loaded;
			return loaded;
		}

		try
		{
			// Title row.
			var name = (sheet.Name ?? "").ToUpperInvariant();
			var x = Text( canvas, name, 24, 38, 34, serif, accent );
			x = Text( canvas, "  CHAOS SPELLS DESIGN SHEET", x, 38, 22, serif, Label );
			var approved = (sheet.Status ?? "").Equals( "Approved", StringComparison.OrdinalIgnoreCase );
			Text( canvas, "   " + (approved ? "APPROVED" : (sheet.Status ?? "DRAFT").ToUpperInvariant()), x, 38, 22, serif, approved ? new SKColor( 0x9C, 0xC9, 0x3A ) : Faint );
			Rule( canvas, 8, 50, Width - 8, 50 );

			var weaponParts = sheet.Parts.Where( IsWeapon ).ToList();
			var otherParts = sheet.Parts.Where( p => !IsWeapon( p ) ).ToList();
			var weaponFull = weaponParts.Select( p => PartRef( sheet, p ) ).FirstOrDefault( r => r is not null && (r.Shows ?? "").ToLowerInvariant().Contains( "full" ) )
				?? FindRef( sheet, new[] { "sword", "scythe", "weapon", "blade", "spear", "staff" }, s => s.Contains( "full" ) && !s.Contains( "full body" ) );
			var hasWeapon = weaponParts.Count > 0 || weaponFull is not null;
			var leftW = hasWeapon ? 990 : Width - 16;
			// Without a weapon column the palette runs along the bottom, so everything below the views ends above it.
			var paletteH = sheet.Palette.Count > 0 ? (hasWeapon ? 150f : 110f) : 0f;
			var areaBottom = hasWeapon || paletteH == 0 ? Height - 8f : Height - 8f - paletteH - 6f;
			var areaH = areaBottom - 546f;

			// Turnaround views.
			var viewW = (leftW - 8 - 3 * 6) / 4f;
			for ( var i = 0; i < Views.Length; i++ )
			{
				var rect = SKRect.Create( 8 + i * (viewW + 6), 58, viewW, 480 );
				var r = FindRef( sheet, Views[i].Words, s => !s.Contains( "up close" ) && !s.Contains( "close-up" ) && !s.Contains( "portrait" ) );
				if ( r is null && i == 0 )
					r = sheet.Refs.FirstOrDefault( x2 => (x2.Shows ?? "").ToLowerInvariant().Contains( "full body" ) ) ?? sheet.Refs.FirstOrDefault();
				Cell( canvas, rect, Views[i].Label, Picture( r ), serif, $"no {Views[i].Label.ToLowerInvariant()} picture yet" );
			}

			// Portrait and eye.
			var portrait = FindRef( sheet, new[] { "portrait", "face" } ) ?? FindRef( sheet, new[] { "head", "helm" } );
			var eye = FindRef( sheet, new[] { "eye" } );
			var portraitH = MathF.Round( (areaH - 6) * 0.65f );
			Cell( canvas, SKRect.Create( 8, 546, 260, portraitH ), "PORTRAIT", Picture( portrait ), serif, "no portrait yet" );
			Cell( canvas, SKRect.Create( 8, 546 + portraitH + 6, 260, areaH - portraitH - 6 ), "EYE DETAIL", Picture( eye ), serif, "no eye close-up yet" );

			// Parts (armour, body, details) with notes.
			var gridX = 276f;
			var gridW = leftW - gridX + 8 - 8;
			// One row for up to 4 parts, else two rows; each row's cells share its full width (no gaps).
			var shown = otherParts.Take( 10 ).ToList();
			var firstRow = shown.Count <= 4 ? shown.Count : (shown.Count + 1) / 2;
			var rowsOf = shown.Count == 0 ? new List<List<DesignPart>>() : new List<List<DesignPart>> { shown.Take( firstRow ).ToList() };
			if ( shown.Count > firstRow )
				rowsOf.Add( shown.Skip( firstRow ).ToList() );
			if ( shown.Count == 0 )
				Cell( canvas, SKRect.Create( gridX, 546, gridW, areaH ), "ARMOUR / OUTFIT BREAKDOWN", null, serif, "no parts written yet (Characters > Design sheet)" );
			var cellH = rowsOf.Count == 2 ? (areaH - 6) / 2 : areaH;
			for ( var row = 0; row < rowsOf.Count; row++ )
			{
				var items = rowsOf[row];
				var cellW = (gridW - (items.Count - 1) * 6) / items.Count;
				for ( var col = 0; col < items.Count; col++ )
				{
					var rect = SKRect.Create( gridX + col * (cellW + 6), 546 + row * (cellH + 6), cellW, cellH );
					PartCell( canvas, rect, items[col], Picture( PartRef( sheet, items[col] ) ), serif, body );
				}
			}

			// Weapon column and palette.
			var rightX = leftW + 6f;
			var rightW = Width - 8 - rightX;
			if ( hasWeapon )
			{
				var detailParts = weaponParts.Where( p => PartRef( sheet, p ) is { } pr && pr != weaponFull ).Take( 2 ).ToList();
				var bottom = Height - 8 - paletteH - (paletteH > 0 ? 6 : 0);
				var detailH = detailParts.Count > 0 ? 230f : 0f;
				var fullH = bottom - 58 - (detailH > 0 ? detailH + 6 : 0);
				var weaponLabel = weaponParts.FirstOrDefault()?.Name is { Length: > 0 } wn ? wn.ToUpperInvariant() : "WEAPON";
				Cell( canvas, SKRect.Create( rightX, 58, rightW, fullH ), weaponLabel + " - FULL VIEW", Picture( weaponFull ), serif, "no full weapon picture yet",
					string.Join( " · ", weaponParts.FirstOrDefault()?.Notes ?? new() ), body );
				for ( var i = 0; i < detailParts.Count; i++ )
				{
					var dw = (rightW - 6) / Math.Max( 1, detailParts.Count );
					PartCell( canvas, SKRect.Create( rightX + i * (dw + 6), 58 + fullH + 6, dw, detailH ), detailParts[i], Picture( PartRef( sheet, detailParts[i] ) ), serif, body );
				}
			}
			if ( paletteH > 0 )
			{
				var top = Height - 8 - paletteH;
				var px = hasWeapon ? rightX : 8f;
				var pw = hasWeapon ? rightW : Width - 16f;
				PaletteCell( canvas, SKRect.Create( px, top, pw, paletteH ), sheet.Palette, serif );
			}
		}
		finally
		{
			foreach ( var b in cache.Values )
				b?.Dispose();
		}
		return bitmap;
	}

	static SKColor AccentOf( CharacterSheet sheet )
	{
		var first = sheet.Palette.Select( s => Parse( s.Hex ) ).FirstOrDefault( c => c is not null && Brightness( c.Value ) > 0.35 );
		return first ?? new SKColor( 0xD8, 0xC0, 0x7A );
	}

	static double Brightness( SKColor c ) => (0.299 * c.Red + 0.587 * c.Green + 0.114 * c.Blue) / 255.0;

	public static SKColor? Parse( string hex )
	{
		hex = (hex ?? "").Trim().TrimStart( '#' );
		if ( hex.Length != 6 || !uint.TryParse( hex, System.Globalization.NumberStyles.HexNumber, null, out var v ) )
			return null;
		return new SKColor( (byte)(v >> 16), (byte)(v >> 8), (byte)v );
	}

	static void Rule( SKCanvas canvas, float x0, float y0, float x1, float y1 )
	{
		using var p = new SKPaint { Color = Line, StrokeWidth = 1, IsAntialias = true };
		canvas.DrawLine( x0, y0, x1, y1, p );
	}

	static float Text( SKCanvas canvas, string text, float x, float y, float size, SKTypeface face, SKColor color, SKTextAlign align = SKTextAlign.Left )
	{
		using var p = new SKPaint { Typeface = face, TextSize = size, Color = color, IsAntialias = true, TextAlign = align };
		canvas.DrawText( text, x, y, p );
		return x + p.MeasureText( text );
	}

	static void Frame( SKCanvas canvas, SKRect rect )
	{
		using var fill = new SKPaint { Color = Panel };
		canvas.DrawRect( rect, fill );
		using var edge = new SKPaint { Color = Line, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
		canvas.DrawRect( rect, edge );
	}

	static SKRect Contain( SKBitmap pic, SKRect box )
	{
		var scale = Math.Min( box.Width / pic.Width, box.Height / pic.Height );
		var w = pic.Width * scale;
		var h = pic.Height * scale;
		return SKRect.Create( box.MidX - w / 2, box.MidY - h / 2, w, h );
	}

	static void DrawPicture( SKCanvas canvas, SKBitmap pic, SKRect box )
	{
		using var p = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
		canvas.DrawBitmap( pic, Contain( pic, box ), p );
	}

	static void Cell( SKCanvas canvas, SKRect rect, string label, SKBitmap pic, SKTypeface serif, string missing, string caption = "", SKTypeface body = null )
	{
		Frame( canvas, rect );
		Text( canvas, label, rect.MidX, rect.Top + 18, 13, serif, Label, SKTextAlign.Center );
		var captionH = string.IsNullOrWhiteSpace( caption ) ? 0 : 22;
		var area = SKRect.Create( rect.Left + 6, rect.Top + 26, rect.Width - 12, rect.Height - 32 - captionH );
		if ( pic is not null )
			DrawPicture( canvas, pic, area );
		else
			Text( canvas, missing, area.MidX, area.MidY, 12, serif, Faint, SKTextAlign.Center );
		if ( captionH > 0 )
			Text( canvas, Fit( caption, rect.Width - 12, 11, body ?? serif ), rect.MidX, rect.Bottom - 9, 11, body ?? serif, Ink, SKTextAlign.Center );
	}

	static void PartCell( SKCanvas canvas, SKRect rect, DesignPart part, SKBitmap pic, SKTypeface serif, SKTypeface body )
	{
		Frame( canvas, rect );
		Text( canvas, Fit( (part.Name ?? "").ToUpperInvariant(), rect.Width - 8, 12, serif ), rect.MidX, rect.Top + 17, 12, serif, Label, SKTextAlign.Center );
		var lines = new List<string>();
		foreach ( var note in part.Notes.Where( n => !string.IsNullOrWhiteSpace( n ) ) )
			lines.AddRange( Wrap( "• " + note.Trim(), rect.Width - 14, 11, body ) );
		var lineH = 14f;
		var maxLines = (int)Math.Max( 1, (rect.Height - 30) * (pic is null ? 1.0 : 0.42) / lineH );
		if ( lines.Count > maxLines )
			lines = lines.Take( maxLines ).ToList();
		var notesH = lines.Count * lineH + (lines.Count > 0 ? 6 : 0);
		var area = SKRect.Create( rect.Left + 6, rect.Top + 24, rect.Width - 12, rect.Height - 30 - notesH );
		if ( pic is not null && area.Height > 20 )
			DrawPicture( canvas, pic, area );
		var y = rect.Bottom - notesH + 8;
		foreach ( var line in lines )
		{
			Text( canvas, line, rect.Left + 8, y + 4, 11, body, Ink );
			y += lineH;
		}
	}

	static void PaletteCell( SKCanvas canvas, SKRect rect, List<Swatch> palette, SKTypeface serif )
	{
		Frame( canvas, rect );
		Text( canvas, "COLOR PALETTE", rect.MidX, rect.Top + 18, 13, serif, Label, SKTextAlign.Center );
		var count = Math.Min( 8, palette.Count );
		var gap = 8f;
		var sw = (rect.Width - 16 - gap * (count - 1)) / Math.Max( 1, count );
		for ( var i = 0; i < count; i++ )
		{
			var box = SKRect.Create( rect.Left + 8 + i * (sw + gap), rect.Top + 28, sw, rect.Height - 62 );
			using ( var fill = new SKPaint { Color = Parse( palette[i].Hex ) ?? Faint } )
				canvas.DrawRect( box, fill );
			using ( var edge = new SKPaint { Color = Line, Style = SKPaintStyle.Stroke } )
				canvas.DrawRect( box, edge );
			var label = Fit( (palette[i].Name ?? "").ToUpperInvariant(), sw + gap - 2, 10, serif );
			Text( canvas, label, box.MidX, rect.Bottom - 12, 10, serif, Ink, SKTextAlign.Center );
		}
	}

	static string Fit( string text, float width, float size, SKTypeface face )
	{
		using var p = new SKPaint { Typeface = face, TextSize = size };
		if ( p.MeasureText( text ) <= width )
			return text;
		while ( text.Length > 1 && p.MeasureText( text + "…" ) > width )
			text = text[..^1];
		return text + "…";
	}

	static List<string> Wrap( string text, float width, float size, SKTypeface face )
	{
		using var p = new SKPaint { Typeface = face, TextSize = size };
		var lines = new List<string>();
		var line = "";
		foreach ( var word in text.Split( ' ', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var tryLine = line.Length == 0 ? word : line + " " + word;
			if ( p.MeasureText( tryLine ) <= width || line.Length == 0 )
				line = tryLine;
			else
			{
				lines.Add( line );
				line = "  " + word;
			}
		}
		if ( line.Length > 0 )
			lines.Add( line );
		return lines;
	}
}
