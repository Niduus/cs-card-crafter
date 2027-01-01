// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.RegularExpressions;
using ChaosSpells.Cards;

namespace CsCardCrafter.Core.Text;

/// <summary>
/// The card's keyword line: every keyword the card has, printed in one paragraph at the top of its text
/// ("Anchored, Exclusive: Ice, Sturdy 1 Usage."). Niduus, 2026-11-03: ALL keywords go in the description's keyword
/// line, so adding a keyword in the crafter adds it there and removing one takes it out, on hand-written text too.
/// </summary>
public static class KeywordLine
{
	static readonly Regex Paragraph = new( @"\{BEG\}(.*?)\{END\}", RegexOptions.Singleline );

	/// <summary>Keywords whose value is a list that can itself hold commas ("Exclusive: Fire, Ice").</summary>
	static readonly string[] ListKeywords = { "Exclusive", "Agnostic", "Bound" };

	/// <summary>The keyword a part of the line starts with ("Sturdy 1 Usage" → Sturdy), or null.</summary>
	public static string KeywordOf( string part )
	{
		var words = Regex.Split( (part ?? "").Trim().TrimEnd( '.' ), @"[\s:]+" ).Where( w => w.Length > 0 ).ToArray();
		for ( var n = Math.Min( 3, words.Length ); n >= 1; n-- )
			if ( CardKeywords.Name( string.Join( " ", words.Take( n ) ) ) is { } name && IsCardKeyword( name ) )
				return name;
		return null;
	}

	static bool IsCardKeyword( string name ) =>
		CardKeywords.Glossary.TryGetValue( name, out var meaning )
		&& CardKeywords.GroupOf( name ) != "Crowd Control"
		&& name is not ("Crowd Control" or "Healing" or "Overhealing" or "Detonate" or "Intercept" or "Seal" or "Reality"
			// Effect words, not keyword-line keywords (game v0.8.164): Oath has its own line, the rest are in effects.
			or "Oath" or "Possess" or "Frozen" or "Exorcise")
		&& !IsGainKeyword( name );

	/// <summary>
	/// Gain keywords (Niduus, 2026-11-28): a player gains them, never a card, so they are written in the effect that
	/// gives them ("you gain Immunity 3") and never in a card's keyword line.
	/// </summary>
	public static bool IsGainKeyword( string name ) => CardKeywords.Name( name ) is "Immunity";

	/// <summary>
	/// The keywords of a paragraph when it is a keyword line (every part a keyword, list keywords may run on), else null.
	/// </summary>
	public static List<(string Keyword, string Text)> Parts( string paragraph )
	{
		var body = (paragraph ?? "").Trim();
		if ( body.EndsWith( '.' ) )
			body = body[..^1];
		if ( body.Length == 0 )
			return null;
		var parts = new List<(string Keyword, string Text)>();
		foreach ( var raw in body.Split( ',' ) )
		{
			var piece = raw.Trim();
			if ( piece.Length == 0 )
				return null;
			if ( KeywordOf( piece ) is { } keyword )
				parts.Add( (keyword, piece) );
			else if ( parts.Count > 0 && ListKeywords.Contains( parts[^1].Keyword ) && !piece.Contains( ' ' ) )
				parts[^1] = (parts[^1].Keyword, parts[^1].Text + ", " + piece);
			else
				return null;
		}
		return parts;
	}

	static string Join( List<(string Keyword, string Text)> parts ) => string.Join( ", ", parts.Select( p => p.Text ) ) + ".";

	/// <summary>How a newly added keyword prints, using the card's own values where it has them.</summary>
	public static string Phrase( CardDefinition card, string keyword ) => keyword switch
	{
		"Exclusive" => "Exclusive: " + CsCardCrafter.Core.Cards.CardParts.MasteryLabel( string.IsNullOrEmpty( card.Mastery ) ? "Fire" : card.Mastery ),
		// "Bound: Crimson, Kitharas" (game v0.8.159): the names and Masteries the card's OP_Bound block allows.
		// "Bound for the Conflict: Ice, Fire, Storm" (Selfish World, game v0.8.249): binds after the effect resolves.
		"Bound" => (BoundForConflict( card ) ? "Bound for the Conflict: " : "Bound: ") + BoundTo( card ),
		// "Sub Cast Shields 2" (Icesheet, game v0.8.208): the boon, then the number, from the card's OP_SubCast block.
		"Sub Cast" => SubCast( card ),
		// "Anchored 2 turns" (The Loyal Phoenix, game v0.8.458): the card's "anchoredTurns" setting counts its owner's turns.
		"Anchored" when !card.PermanentAnchored && card.AnchoredRounds > 0 && card.KeywordParams?.GetValueOrDefault( "anchoredTurns" ) == "true"
			=> $"Anchored {card.AnchoredRounds} turn{(card.AnchoredRounds == 1 ? "" : "s")}",
		"Anchored" when !card.PermanentAnchored && card.AnchoredRounds > 0 => $"Anchored {card.AnchoredRounds} Rounds",
		"Lifesteal" when card.LifestealFlat > 0 && card.LifestealPercent > 0 => $"Lifesteal: {card.LifestealFlat} + {card.LifestealPercent}%",
		"Lifesteal" when card.LifestealPercent > 0 => $"Lifesteal: {card.LifestealPercent}%",
		"Lifesteal" when card.LifestealFlat > 0 => $"Lifesteal: {card.LifestealFlat}",
		"Sturdy" or "Rooted" or "Sanctified" or "Tethered" => Usages( card, keyword ),
		// "Guard 725" (Shaang, game v0.8.160): the card's "guardAmount" setting.
		"Guard" => "Guard " + (card.KeywordParams?.GetValueOrDefault( "guardAmount" ) is { Length: > 0 } g ? g : "725"),
		// "Incubate 3", "Crescendo 150", "Thaw 2", "Haunt 3" (game v0.8.164): the card's keyword value.
		// "Assault 1" (Nyxara the Maledictus, game v0.8.403): extra Combats, the card's "assaultCount" setting.
		"Incubate" or "Crescendo" or "Thaw" or "Haunt" or "Assault" => keyword + " " + (card.KeywordParams?.GetValueOrDefault( ValueKey( keyword ) ) is { Length: > 0 } v ? v : ValueDefault( keyword )),
		_ => keyword,
	};

	/// <summary>The keyword setting that holds a valued keyword's X ("incubateAmount"), as the game reads it.</summary>
	public static string ValueKey( string keyword ) => keyword switch
	{
		"Incubate" => "incubateAmount",
		"Crescendo" => "crescendoAmount",
		"Thaw" => "thawRounds",
		"Haunt" => "hauntAmount",
		"Assault" => "assaultCount",
		_ => "",
	};

	static string ValueDefault( string keyword ) => keyword switch { "Crescendo" => "100", "Thaw" => "2", "Assault" => "1", _ => "3" };

	/// <summary>
	/// Reads usage counts typed in the keyword line ("Sanctified 2 Usages", "Sturdy 3 Usages") into the card's keyword
	/// settings ("sanctifiedUsages"), which the game plays by. Type the number in the line; this keeps them in step.
	/// </summary>
	public static void ReadUsages( CardDefinition card )
	{
		if ( card is null )
			return;
		var line = Paragraph.Matches( card.Description ?? "" ).Select( m => Parts( m.Groups[1].Value ) ).FirstOrDefault( p => p is not null );
		if ( line is null )
			return;
		card.KeywordParams ??= new();
		foreach ( var (keyword, text) in line )
		{
			// "Guard 900" typed in the line is the card's Guard amount (Shaang, game v0.8.160).
			if ( keyword == "Guard" && Regex.Match( text, @"Guard\s+(\d+)", RegexOptions.IgnoreCase ) is { Success: true } guard )
			{
				card.KeywordParams["guardAmount"] = guard.Groups[1].Value;
				continue;
			}
			// "Incubate 4", "Crescendo 150", "Thaw 2", "Haunt 3" typed in the line are the card's keyword values (game v0.8.164).
			if ( ValueKey( keyword ) is { Length: > 0 } valueKey )
			{
				if ( Regex.Match( text, keyword + @"\s+(\d+)", RegexOptions.IgnoreCase ) is { Success: true } value )
					card.KeywordParams[valueKey] = value.Groups[1].Value;
				continue;
			}
			if ( keyword is not ("Sturdy" or "Rooted" or "Sanctified" or "Tethered") )
				continue;
			var match = Regex.Match( text, @"(\d+)(?:\s+Usages?)?\s*$", RegexOptions.IgnoreCase );
			var key = char.ToLowerInvariant( keyword[0] ) + keyword[1..] + "Usages";
			if ( match.Success && int.TryParse( match.Groups[1].Value, out var n ) && n > 1 )
				card.KeywordParams[key] = n.ToString();
			else
				card.KeywordParams.Remove( key );
		}
	}

	/// <summary>"Sub Cast Shield 1" / "Sub Cast Shields 2" as the card's OP_SubCast block holds it, else its "subCastKind"/"subCastCount" settings.</summary>
	static string SubCast( CardDefinition card )
	{
		var op = (card.Effects ?? new()).SelectMany( e => e.Always ).FirstOrDefault( o => o.Op == ChaosSpells.Rules.Blocks.SubCastBlock.OpId );
		if ( op is not null )
			return ChaosSpells.Rules.BlockRegistry.Get( op.Op ).Text( op );
		var kind = card.KeywordParams?.GetValueOrDefault( "subCastKind" ) is { Length: > 0 } k ? k : "Shield";
		var count = card.KeywordParams?.GetValueOrDefault( "subCastCount" ) is { Length: > 0 } c ? c : "1";
		return ChaosSpells.Rules.Blocks.SubCastBlock.Words( kind, int.TryParse( count, out var n ) ? Math.Max( 1, n ) : 1 );
	}

	/// <summary>The Bound list as the card's OP_Bound block holds it ("Crimson, Kitharas"), else its "boundTo" setting.</summary>
	static string BoundTo( CardDefinition card )
	{
		var op = (card.Effects ?? new()).SelectMany( e => e.Always ).FirstOrDefault( o => o.Op == "OP_Bound" );
		if ( op is not null && op.Params.TryGetValue( "To", out var to ) && !string.IsNullOrWhiteSpace( to ) )
			return to.Trim();
		return card.KeywordParams is not null && card.KeywordParams.TryGetValue( "boundTo", out var kp ) && !string.IsNullOrWhiteSpace( kp ) ? kp.Trim() : "Kitharas";
	}

	/// <summary>Whether the card's OP_Bound block (else its "boundFor" setting) binds for the rest of the Conflict.</summary>
	static bool BoundForConflict( CardDefinition card )
	{
		var op = (card.Effects ?? new()).SelectMany( e => e.Always ).FirstOrDefault( o => o.Op == "OP_Bound" );
		if ( op is not null )
			return ChaosSpells.Rules.BlockRegistry.Get<ChaosSpells.Rules.Blocks.BoundBlock>().ForConflict( op );
		return card.KeywordParams is not null && card.KeywordParams.TryGetValue( "boundFor", out var f ) && f.Trim().Equals( "Conflict", StringComparison.OrdinalIgnoreCase );
	}

	/// <summary>"Sanctified 2 Usages" (Djinn of all Crazed): the card's own count ("sanctifiedUsages"), 1 when it has none.</summary>
	static string Usages( CardDefinition card, string keyword )
	{
		var key = char.ToLowerInvariant( keyword[0] ) + keyword[1..] + "Usages";
		var count = card.KeywordParams is not null && card.KeywordParams.TryGetValue( key, out var text ) && int.TryParse( text, out var n ) && n > 0 ? n : 1;
		// "Sanctified 1" (The Loyal Phoenix, Niduus 2026-12-31): the card's keyword block prints the count alone.
		if ( CountOnly( card, keyword ) )
			return $"{keyword} {count}";
		return $"{keyword} {count} Usage" + (count == 1 ? "" : "s");
	}

	/// <summary>
	/// Whether the keyword's count prints alone ("Sturdy 1"): always, unless the card's own keyword block turns the
	/// "Usage" word back on (Niduus 2027-01-01: no "Usage" on any card).
	/// </summary>
	public static bool CountOnly( CardDefinition card, string keyword ) =>
		!(card?.Effects ?? new()).SelectMany( e => e.Always ).Any( o => o.Op == "OP_" + keyword && !ChaosSpells.Rules.Blocks.UsageKeywordBlock.CountOnly( o ) );

	/// <summary>
	/// The description with every keyword of the card in its keyword line: missing ones are added at the end of the
	/// line, and a card with no line gets one at the top (after any "Activate only if" line). Nothing else changes.
	/// </summary>
	public static string Ensure( CardDefinition card, string description )
	{
		var text = description ?? "";
		var wanted = (card.Keywords ?? new()).Select( k => CardKeywords.Name( k ) ).Where( n => n is not null && IsCardKeyword( n ) ).Distinct().ToList();
		if ( wanted.Count == 0 )
			return text;
		var paragraphs = Paragraph.Matches( text ).ToList();
		var line = paragraphs.FirstOrDefault( m => Parts( m.Groups[1].Value ) is not null );
		var parts = line is not null ? Parts( line.Groups[1].Value ) : new();
		var missing = wanted.Where( w => !parts.Any( p => p.Keyword == w ) ).ToList();
		if ( missing.Count == 0 )
			return text;
		parts.AddRange( missing.Select( m => (m, Phrase( card, m )) ) );
		// Bound leads the line, the way the game prints it ("Bound: Kitharas, Sturdy 1."): it says what the card allows.
		var bound = parts.FindIndex( p => p.Keyword == "Bound" );
		if ( bound > 0 )
		{
			var part = parts[bound];
			parts.RemoveAt( bound );
			parts.Insert( 0, part );
		}
		if ( line is not null )
			return text[..line.Groups[1].Index] + Join( parts ) + text[(line.Groups[1].Index + line.Groups[1].Length)..];
		if ( paragraphs.Count == 0 )
			return "{BEG}" + Join( parts ) + "{END}" + (text.Trim().Length > 0 ? "\n{BEG}" + text.Trim() + "{END}" : "");
		// A new line goes first, after any innate "Activate only if" lines, with the same break the text uses.
		var before = paragraphs.TakeWhile( m => m.Groups[1].Value.TrimStart().StartsWith( "Activate only if", StringComparison.OrdinalIgnoreCase ) ).Count();
		var gap = text.Contains( "{END}\n{BEG}" ) ? "\n" : "";
		if ( before == 0 )
			return "{BEG}" + Join( parts ) + "{END}" + gap + text;
		var end = paragraphs[before - 1].Index + paragraphs[before - 1].Length;
		return text[..end] + gap + "{BEG}" + Join( parts ) + "{END}" + text[end..];
	}

	/// <summary>The description with <paramref name="keyword"/> taken out of the keyword line (the line goes when it empties).</summary>
	public static string Remove( string description, string keyword )
	{
		var text = description ?? "";
		var name = CardKeywords.Name( keyword ) ?? keyword;
		var line = Paragraph.Matches( text ).FirstOrDefault( m => Parts( m.Groups[1].Value ) is { } ps && ps.Any( x => x.Keyword == name ) );
		if ( line is null )
			return text;
		var parts = Parts( line.Groups[1].Value ).Where( p => p.Keyword != name ).ToList();
		if ( parts.Count > 0 )
			return text[..line.Groups[1].Index] + Join( parts ) + text[(line.Groups[1].Index + line.Groups[1].Length)..];
		// The line is empty now: take it out with the break after it.
		var after = line.Index + line.Length;
		if ( after < text.Length && text[after] == '\n' )
			after++;
		return text[..line.Index] + text[after..];
	}
}
