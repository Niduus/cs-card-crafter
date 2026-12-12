// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.RegularExpressions;

namespace CsArtMaker.Characters;

/// <summary>
/// Design locks for every character: each part of the look with a colour (eyes, hair, armour, scales, wings, horns,
/// cape, skin) is held to its colours, and the colours it drifts into are kept out ("amber eyes", "purple armor").
/// Locks typed on a sheet replace the automatic one for that part. A weapon's colours never bleed into the rest of
/// the character, and when the weapon is not in the picture none of its colours, glow or lightning are either.
/// </summary>
public static class DesignLocks
{
	/// <summary>Colour families: the first word is the one used in "avoid" phrases.</summary>
	static readonly (string Family, string[] Words)[] Families =
	{
		("red", new[] { "red", "crimson", "scarlet", "ruby", "blood", "maroon", "vermilion" }),
		("orange", new[] { "orange", "amber" }),
		("yellow", new[] { "yellow", "gold", "golden", "blonde", "blond" }),
		("green", new[] { "green", "lime", "emerald", "jade" }),
		("blue", new[] { "blue", "cyan", "azure", "sapphire", "teal", "navy", "indigo" }),
		("purple", new[] { "purple", "violet", "lavender", "lilac", "amethyst", "magenta" }),
		("pink", new[] { "pink", "rose" }),
		("white", new[] { "white", "silver", "pearl", "platinum", "pale", "snow" }),
		("black", new[] { "black", "ebony", "obsidian", "jet" }),
		("brown", new[] { "brown", "bronze", "copper", "chestnut", "tan" }),
		("grey", new[] { "grey", "gray", "silver", "steel", "ash" }),
	};

	/// <summary>Part name, how to find it in a look phrase, and the noun used in avoid phrases.</summary>
	static readonly (string Part, Regex Find, string Noun)[] PartsFound =
	{
		("eyes", new Regex( @"\beyes?\b|\birises\b", RegexOptions.IgnoreCase ), "eyes"),
		("hair", new Regex( @"\bhair\b", RegexOptions.IgnoreCase ), "hair"),
		("armour", new Regex( @"\barmou?r\b|\bbreastplate\b|\bpauldrons?\b|\bplate\b|\bgauntlets?\b|\bgreaves\b", RegexOptions.IgnoreCase ), "armor"),
		("scales", new Regex( @"\bscales?\b|\bscaled\b", RegexOptions.IgnoreCase ), "scales"),
		("wings", new Regex( @"\bwings?\b", RegexOptions.IgnoreCase ), "wings"),
		("horns", new Regex( @"\bhorns?\b|\bhorned\b", RegexOptions.IgnoreCase ), "horns"),
		("cape", new Regex( @"\bcape\b|\bcloak\b|\bmantle\b", RegexOptions.IgnoreCase ), "cape"),
		("skin", new Regex( @"\bskin\b|\bcomplexion\b", RegexOptions.IgnoreCase ), "skin"),
	};

	/// <summary>Weapon words: a phrase with one of these is about the weapon, not the body or armour.</summary>
	public static readonly Regex WeaponWords = new( @"\b(sword|swords|blade|greatsword|weapon|scythe|spear|axe|staff|hilt|crossguard|katana|lance|dagger|bow)\b", RegexOptions.IgnoreCase );

	/// <summary>The colour families named in a piece of text.</summary>
	public static HashSet<string> FamiliesIn( string text )
	{
		var set = new HashSet<string>();
		var lower = (text ?? "").ToLowerInvariant();
		foreach ( var (family, words) in Families )
			if ( words.Any( w => Regex.IsMatch( lower, $@"(?<![a-z]){w}(?![a-z])" ) ) )
				set.Add( family );
		return set;
	}

	static List<string> Phrases( string look ) =>
		(look ?? "").Split( ',' ).Select( p => p.Trim() ).Where( p => p.Length > 0 ).ToList();

	/// <summary>Look phrases split at "and"/"with" so "black dragon with red eyes" gives "black dragon" and "red eyes".</summary>
	static List<string> Pieces( string look )
	{
		var list = new List<string>();
		foreach ( var phrase in Phrases( look ) )
		{
			// A piece naming no part belongs to the one before ("black hair in a high bun with loose strands
			// glowing blue": the blue strands are part of the hair, so blue hair is not kept out).
			var parts = Regex.Split( phrase, @"\s+(?:and|with|over|under)\s+", RegexOptions.IgnoreCase ).Select( p => p.Trim() ).Where( p => p.Length > 0 ).ToList();
			var merged = new List<string>();
			foreach ( var piece in parts )
			{
				if ( merged.Count > 0 && PartOf( piece ) is null )
					merged[^1] += " with " + piece;
				else
					merged.Add( piece );
			}
			list.AddRange( merged );
		}
		return list;
	}

	/// <summary>Which part a piece is about: the part whose word comes last ("horned black helm" is the helm, not horns).</summary>
	static string PartOf( string piece ) =>
		PartsFound.Select( p => (p.Part, Index: p.Find.Matches( piece ).Select( m => m.Index ).DefaultIfEmpty( -1 ).Max()) )
			.Where( x => x.Index >= 0 ).OrderByDescending( x => x.Index ).Select( x => x.Part ).FirstOrDefault();

	/// <summary>The noun used for a part in avoid phrases ("armour" -> "armor").</summary>
	static string NounOf( string part ) =>
		PartsFound.FirstOrDefault( p => p.Part.Equals( part, StringComparison.OrdinalIgnoreCase ) ).Noun ?? part.ToLowerInvariant();

	/// <summary>"amber eyes", "orange eyes"...: every colour family this part is not.</summary>
	static List<string> AvoidFor( string part, HashSet<string> keep )
	{
		var noun = NounOf( part );
		return Families.Select( f => f.Family ).Where( f => !keep.Contains( f ) )
			// Silver sits in white and grey: either kept keeps both.
			.Where( f => !(f == "grey" && keep.Contains( "white" )) && !(f == "white" && keep.Contains( "grey" )) )
			.Select( f => f == "orange" && noun == "eyes" ? "amber eyes" : $"{f} {noun}" ).ToList();
	}

	/// <summary>Locks made from the sheet's look: one per part that names a colour.</summary>
	public static List<DesignLock> Auto( CharacterSheet sheet )
	{
		var list = new List<DesignLock>();
		var pieces = Pieces( sheet.Look ).Where( p => !WeaponWords.IsMatch( p ) ).ToList();
		foreach ( var (part, _, _) in PartsFound )
		{
			var mine = pieces.Where( p => PartOf( p ) == part ).ToList();
			if ( mine.Count == 0 )
				continue;
			var keep = FamiliesIn( string.Join( " ", mine ) );
			if ( keep.Count == 0 )
				continue;
			list.Add( new DesignLock { Part = part, Keep = string.Join( ", ", mine ), Avoid = AvoidFor( part, keep ), Auto = true } );
		}
		return list;
	}

	/// <summary>The locks in force: typed ones, plus automatic ones for parts with no typed lock.</summary>
	public static List<DesignLock> Effective( CharacterSheet sheet )
	{
		var typed = (sheet.Locks ?? new()).Where( l => !string.IsNullOrWhiteSpace( l.Part ) )
			.Select( l => new DesignLock { Part = l.Part.Trim(), Keep = l.Keep ?? "", Avoid = new List<string>( l.Avoid ?? new() ) } ).ToList();
		foreach ( var l in typed.Where( l => l.Avoid.Count == 0 && !string.IsNullOrWhiteSpace( l.Keep ) ) )
		{
			// A typed lock with no avoid list still keeps out the other colours.
			var keep = FamiliesIn( l.Keep );
			if ( keep.Count > 0 && PartsFound.Any( p => p.Part.Equals( l.Part, StringComparison.OrdinalIgnoreCase ) ) )
				l.Avoid = AvoidFor( l.Part, keep );
		}
		var auto = Auto( sheet ).Where( a => !typed.Any( t => t.Part.Equals( a.Part, StringComparison.OrdinalIgnoreCase ) ) );
		return typed.Concat( auto ).ToList();
	}

	/// <summary>Colours only the weapon has (not the body or armour): these must not bleed into the rest.</summary>
	public static HashSet<string> WeaponOnlyColours( CharacterSheet sheet )
	{
		var phrases = Phrases( sheet.Look ).Concat( sheet.Must ?? new() ).ToList();
		var weapon = FamiliesIn( string.Join( " ", phrases.Where( p => WeaponWords.IsMatch( p ) ) ) );
		var rest = FamiliesIn( string.Join( " ", phrases.Where( p => !WeaponWords.IsMatch( p ) ) ) );
		weapon.ExceptWith( rest );
		return weapon;
	}

	/// <summary>
	/// What the weapon's colours look like when they bleed: with the weapon in the picture these are kept off the
	/// armour and body; with no weapon they are kept out of the whole picture.
	/// </summary>
	public static List<string> WeaponBleed( CharacterSheet sheet, bool weaponShown )
	{
		var list = new List<string>();
		if ( !CsArtMaker.Prompting.Limits.IsOn( "weapons" ) )
			return list;
		foreach ( var f in WeaponOnlyColours( sheet ) )
		{
			list.Add( $"{f} armor" );
			list.Add( $"{f} pauldrons" );
			list.Add( $"{f} trim" );
			if ( !weaponShown )
			{
				list.Add( $"{f} glow" );
				list.Add( $"{f} lightning" );
				list.Add( $"{f} runes" );
				list.Add( $"{f} light" );
				list.Add( $"{f} aura" );
			}
		}
		return list;
	}

	/// <summary>
	/// The prompt words of one character's locks: kept parts weighted up, drifts kept out. Avoid phrases another
	/// character in the same picture actually has ("blue eyes" when the other one's eyes are blue) are left out.
	/// </summary>
	public static (List<string> Keep, string Avoid) ForPrompt( CharacterSheet sheet, IEnumerable<CharacterSheet> others, bool weaponShown = true )
	{
		if ( !CsArtMaker.Prompting.Limits.IsOn( "characters" ) )
			return (new List<string>(), WeaponBleed( sheet, weaponShown ) is { Count: > 0 } b ? $"({string.Join( ", ", b )}:1.25)" : "");
		var locks = Effective( sheet );
		if ( !weaponShown )
			locks = locks.Where( l => !WeaponWords.IsMatch( l.Part ) ).ToList();
		var keep = locks.Where( l => !string.IsNullOrWhiteSpace( l.Keep ) ).Select( l => $"({l.Keep.Trim()}:1.2)" ).ToList();
		var theirs = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		foreach ( var o in others ?? Enumerable.Empty<CharacterSheet>() )
			foreach ( var l in Effective( o ) )
				foreach ( var f in FamiliesIn( l.Keep ) )
					theirs.Add( $"{f} {NounOf( l.Part )}" );
		var avoid = locks.SelectMany( l => l.Avoid ).Concat( WeaponBleed( sheet, weaponShown ) )
			.Where( a => !string.IsNullOrWhiteSpace( a ) && !theirs.Contains( a.Trim() ) )
			.Distinct( StringComparer.OrdinalIgnoreCase ).ToList();
		return (keep, avoid.Count > 0 ? $"({string.Join( ", ", avoid )}:1.25)" : "");
	}

	/// <summary>A lock as one editable line: "eyes = vivid crimson red eyes | amber eyes, orange eyes".</summary>
	public static string ToLine( DesignLock l ) =>
		$"{l.Part} = {l.Keep}" + (l.Avoid.Count > 0 ? " | " + string.Join( ", ", l.Avoid ) : "");

	/// <summary>Reads lines written by <see cref="ToLine"/> (the avoid part is optional).</summary>
	public static List<DesignLock> FromLines( IEnumerable<string> lines )
	{
		var list = new List<DesignLock>();
		foreach ( var raw in lines ?? Enumerable.Empty<string>() )
		{
			var line = raw.Trim();
			var eq = line.IndexOf( '=' );
			if ( eq <= 0 )
				continue;
			var rest = line[(eq + 1)..];
			var bar = rest.IndexOf( '|' );
			list.Add( new DesignLock
			{
				Part = line[..eq].Trim(),
				Keep = (bar >= 0 ? rest[..bar] : rest).Trim(),
				Avoid = bar >= 0 ? rest[(bar + 1)..].Split( ',' ).Select( a => a.Trim() ).Where( a => a.Length > 0 ).ToList() : new(),
			} );
		}
		return list;
	}
}
