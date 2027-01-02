// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CsArtMaker.Engine;

/// <summary>How one character in a new picture compares with their references.</summary>
public sealed class CharacterCheck
{
	public string Name { get; set; } = "";
	/// <summary>0 (someone else) .. 100 (same design).</summary>
	public int Score { get; set; }
	/// <summary>Concrete fixes, e.g. "pauldrons should be smooth black domes, not spiked purple ones".</summary>
	public List<string> Differences { get; set; } = new();
}

/// <summary>The likeness check's verdict on one picture.</summary>
public sealed class CheckReport
{
	public List<CharacterCheck> Characters { get; set; } = new();
	public bool AnatomyOk { get; set; } = true;
	public bool TextFound { get; set; }
	public bool UnaskedWeapon { get; set; }

	/// <summary>The worst character's score, less points for broken anatomy, text or an unasked weapon.</summary>
	public int Score =>
		Math.Clamp( (Characters.Count == 0 ? 100 : Characters.Min( c => c.Score ))
			- (AnatomyOk ? 0 : 15) - (TextFound ? 10 : 0) - (UnaskedWeapon ? 15 : 0), 0, 100 );

	/// <summary>Every fix to ask for on the next try.</summary>
	public List<string> Fixes()
	{
		var list = Characters.SelectMany( c => c.Differences.Where( d => !string.IsNullOrWhiteSpace( d ) ).Select( d => $"{c.Name}: {d.Trim().TrimEnd( '.' )}" ) ).ToList();
		if ( !AnatomyOk )
			list.Add( "fix the anatomy: one head, two arms, two legs, five fingers on each hand" );
		if ( TextFound )
			list.Add( "remove all text, letters, signatures and watermarks" );
		if ( UnaskedWeapon )
			list.Add( "no weapon at all: empty hands" );
		return list;
	}

	public string Short() =>
		$"likeness {Score}/100" + (Characters.Count > 1 ? " (" + string.Join( ", ", Characters.Select( c => $"{c.Name} {c.Score}" ) ) + ")" : "");
}

/// <summary>Builds the likeness-check question and reads the answer.</summary>
public static class NanoCheck
{
	/// <summary>
	/// The question for the checking model. Picture 1 is the new picture; the rest are the approved references,
	/// numbered from 2 in the order given.
	/// </summary>
	public static string Question( IEnumerable<string> names, IReadOnlyList<string> referenceLabels, IEnumerable<string> designNotes, bool weaponAsked )
	{
		var sb = new System.Text.StringBuilder();
		sb.AppendLine( "You are a strict art director checking that a NEW picture keeps each character's established, approved design." );
		sb.AppendLine( "Picture 1 is the NEW picture. The other pictures are the approved references:" );
		for ( var i = 0; i < referenceLabels.Count; i++ )
			sb.AppendLine( $"{i + 2}. {referenceLabels[i]}" );
		var notes = designNotes?.Where( n => !string.IsNullOrWhiteSpace( n ) ).ToList() ?? new();
		if ( notes.Count > 0 )
		{
			sb.AppendLine( "Approved design notes:" );
			foreach ( var n in notes )
				sb.AppendLine( "- " + n );
		}
		sb.AppendLine( $"Characters to check: {string.Join( ", ", names )}." );
		sb.AppendLine( "Compare ONLY identity and design: face shape and features, eyes and eye colour, skin tone, hair style, length and colour, body build and proportions, every armour and outfit piece, its shape and colours, and the weapon if one is shown. IGNORE pose, camera angle, framing, lighting, background and painting style." );
		sb.AppendLine( weaponAsked ? "A weapon was asked for; if shown it must match its reference." : "NO weapon was asked for: any weapon in picture 1 is a mistake." );
		sb.AppendLine( "Score each character 0-100: 100 = the same design, 85 = only tiny details off, 70 = one piece or colour clearly different, 50 = several pieces different, below 40 = looks like someone else." );
		sb.AppendLine( "For every difference, write one short concrete fix saying what it must be instead, e.g. \"pauldrons must be smooth black domes, not spiked purple ones\". No praise, no differences of pose or style." );
		sb.AppendLine( "Answer ONLY this JSON: {\"characters\":[{\"name\":\"...\",\"score\":0,\"differences\":[\"...\"]}],\"anatomy_ok\":true,\"text_found\":false,\"unasked_weapon\":false}" );
		return sb.ToString().Trim();
	}

	/// <summary>Reads the checking model's JSON (tolerates code fences and words around it). Null when it can't.</summary>
	public static CheckReport Parse( string answer )
	{
		if ( string.IsNullOrWhiteSpace( answer ) )
			return null;
		var start = answer.IndexOf( '{' );
		var end = answer.LastIndexOf( '}' );
		if ( start < 0 || end <= start )
			return null;
		try
		{
			using var doc = JsonDocument.Parse( answer[start..(end + 1)] );
			var root = doc.RootElement;
			var report = new CheckReport();
			if ( root.TryGetProperty( "characters", out var chars ) && chars.ValueKind == JsonValueKind.Array )
				foreach ( var c in chars.EnumerateArray() )
				{
					var check = new CharacterCheck
					{
						Name = c.TryGetProperty( "name", out var n ) ? n.GetString() ?? "" : "",
						Score = c.TryGetProperty( "score", out var s ) ? Number( s ) : 0,
					};
					if ( c.TryGetProperty( "differences", out var d ) && d.ValueKind == JsonValueKind.Array )
						check.Differences.AddRange( d.EnumerateArray().Where( x => x.ValueKind == JsonValueKind.String ).Select( x => x.GetString() ).Take( 8 ) );
					report.Characters.Add( check );
				}
			report.AnatomyOk = !root.TryGetProperty( "anatomy_ok", out var a ) || a.ValueKind != JsonValueKind.False;
			report.TextFound = root.TryGetProperty( "text_found", out var t ) && t.ValueKind == JsonValueKind.True;
			report.UnaskedWeapon = root.TryGetProperty( "unasked_weapon", out var w ) && w.ValueKind == JsonValueKind.True;
			return report.Characters.Count == 0 ? null : report;
		}
		catch ( JsonException )
		{
			return null;
		}
	}

	static int Number( JsonElement e ) =>
		Math.Clamp( e.ValueKind == JsonValueKind.Number ? (int)Math.Round( e.GetDouble() )
			: e.ValueKind == JsonValueKind.String && int.TryParse( Regex.Match( e.GetString() ?? "", @"\d+" ).Value, out var v ) ? v : 0, 0, 100 );

	/// <summary>The corrections block added to the prompt for the next try.</summary>
	public static string Corrections( CheckReport report ) =>
		"CORRECTIONS: the last try drifted from the reference pictures. Keep the scene, but fix each of these so the design matches the references exactly:\n"
		+ string.Join( "\n", report.Fixes().Take( 12 ).Select( f => "- " + f ) );
}
