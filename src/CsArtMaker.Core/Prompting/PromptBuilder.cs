// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.RegularExpressions;
using CsArtMaker.Characters;

namespace CsArtMaker.Prompting;

/// <summary>The finished prompts for the engine, and what went into them (shown so nothing is hidden).</summary>
public sealed record BuiltPrompt( string Positive, string Negative, List<string> Characters, string Mastery );

/// <summary>
/// Turns a plain description into engine prompts: the scene first (it matters most), then each named
/// character's sheet (their look, must-haves and corrections), the Mastery mood, the house style, and every
/// active style rule. Never-rules go into the avoid prompt.
/// </summary>
public static class PromptBuilder
{
	public static BuiltPrompt Build( string scene, string mastery, IEnumerable<CharacterSheet> characters, StyleRules rules, bool houseStyle = true, double pop = 0 )
	{
		var positive = new List<string>();
		var negative = new List<string>();
		var names = new List<string>();
		if ( !string.IsNullOrWhiteSpace( scene ) )
			positive.Add( scene.Trim().TrimEnd( '.' ) );

		var everyone = (characters ?? Enumerable.Empty<CharacterSheet>()).ToList();
		foreach ( var c in everyone )
		{
			names.Add( c.Name );
			var words = new List<string>();
			// Design locks: the locked parts weighted up, their drifts and the weapon's colour bleed kept out.
			var (lockKeep, lockAvoid) = DesignLocks.ForPrompt( c, everyone.Where( o => o != c ), !c.WeaponHidden );
			var look = c.Look ?? "";
			foreach ( var k in lockKeep )
			{
				var plain = k[1..k.LastIndexOf( ':' )];
				if ( look.Contains( plain, StringComparison.OrdinalIgnoreCase ) && plain.Length > 0 )
					look = look.Replace( plain, k, StringComparison.OrdinalIgnoreCase );
				else
					look = look.Length > 0 ? look + ", " + k : k;
			}
			if ( !string.IsNullOrWhiteSpace( look ) )
				words.Add( look.Trim() );
			if ( lockAvoid.Length > 0 )
				negative.Add( lockAvoid );
			words.AddRange( c.Must.Where( m => !string.IsNullOrWhiteSpace( m ) ).Select( m => m.Trim() ) );
			words.AddRange( c.Notes.Where( n => n.Active && !string.IsNullOrWhiteSpace( n.AddWords ) ).Select( n => n.AddWords.Trim() ) );
			var trigger = !string.IsNullOrWhiteSpace( c.Lora ) && File.Exists( c.Lora ) && !string.IsNullOrWhiteSpace( c.LoraTrigger ) ? c.LoraTrigger.Trim() + " " : "";
			if ( words.Count > 0 || trigger.Length > 0 )
				positive.Add( $"{trigger}{c.Name}: {string.Join( ", ", words )}".TrimEnd( ':', ' ' ) );
			negative.AddRange( c.Never.Where( m => !string.IsNullOrWhiteSpace( m ) )
				.Where( m => Limits.IsOn( "dragons" ) || !Limits.DragonWords.Contains( m.Trim().ToLowerInvariant() ) ).Select( m => m.Trim() ) );
			negative.AddRange( c.Notes.Where( n => n.Active && !string.IsNullOrWhiteSpace( n.AvoidWords ) ).Select( n => n.AvoidWords.Trim() ) );
		}

		var style = MasteryStyles.Get( mastery );
		if ( !string.IsNullOrWhiteSpace( style.Words ) )
			positive.Add( style.Words );
		if ( !string.IsNullOrWhiteSpace( style.Avoid ) )
			negative.Add( style.Avoid );

		if ( houseStyle )
		{
			positive.Add( MasteryStyles.House );
			negative.Add( Limits.IsOn( "text" ) ? MasteryStyles.HouseAvoid : MasteryStyles.HouseAvoidNoText );
		}
		if ( pop > 0 )
			positive.Add( MasteryStyles.Pop( pop ) );
		// App limit, whatever the settings: never nude.
		negative.Add( Limits.AlwaysAvoid );
		foreach ( var note in rules?.Notes.Where( n => n.Active ) ?? Enumerable.Empty<Note>() )
		{
			if ( !string.IsNullOrWhiteSpace( note.AddWords ) )
				positive.Add( note.AddWords.Trim() );
			if ( !string.IsNullOrWhiteSpace( note.AvoidWords ) )
				negative.Add( note.AvoidWords.Trim() );
		}
		return new BuiltPrompt( string.Join( ", ", positive ), string.Join( ", ", negative ), names, style.Name );
	}

	/// <summary>
	/// The characters whose name or alias appears in the text (whole words, any case). A name inside a longer
	/// matched name counts only for the longer one ("Inspired Nyxara" is not also plain "Nyxara").
	/// </summary>
	public static List<CharacterSheet> Mentioned( string text, IEnumerable<CharacterSheet> all )
	{
		if ( string.IsNullOrWhiteSpace( text ) )
			return new();
		var hits = new List<(CharacterSheet Sheet, int Start, int End)>();
		foreach ( var c in all )
		{
			foreach ( var key in new[] { c.Name }.Concat( c.Aliases ).Where( k => !string.IsNullOrWhiteSpace( k ) ) )
			{
				foreach ( Match m in Regex.Matches( text, $@"(?<![\w]){Regex.Escape( key.Trim() )}(?![\w])", RegexOptions.IgnoreCase ) )
					hits.Add( (c, m.Index, m.Index + m.Length) );
			}
		}
		var kept = hits.Where( h => !hits.Any( o => o.Sheet != h.Sheet && o.Start <= h.Start && o.End >= h.End && (o.End - o.Start) > (h.End - h.Start) ) );
		return kept.OrderBy( h => h.Start ).Select( h => h.Sheet ).Distinct().ToList();
	}
}
