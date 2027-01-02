// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.RegularExpressions;
using CsArtMaker.Characters;

namespace CsArtMaker.Prompting;

/// <summary>
/// One built-in rule of the app: what it is, and what the app does about it. Switchable ones can be turned off in
/// Settings (for example when the text finder flags something that isn't text).
/// </summary>
public sealed record Limit( string Id, string Name, string Rule, string What, bool Switchable = true );

/// <summary>
/// Every restriction the app applies on its own, in one place, so the Create tab, Settings and Claude can show them.
/// <see cref="Notices"/> says which of them touch one request, before anything is painted.
/// </summary>
public static class Limits
{
	public static readonly IReadOnlyList<Limit> All = new[]
	{
		new Limit( "nudity", "No nude or sexual pictures", "Characters are always clothed.",
			"Asking for nude/naked/topless, or taking armour off, gives plain fitted clothes. The engine is also always told to avoid nudity. Always on.", false ),
		new Limit( "text", "No text, ever", "No writing, signatures, watermarks, logos or usernames in any picture.",
			"Text words are kept out of every prompt; the text finder reads each finished picture and repaints anything it finds; the bottom corners are cleaned. Off: no text finder, no corner clean-up, text words allowed." ),
		new Limit( "characters", "Characters stay 1:1", "Face, eyes, hair style and length, body proportions and attire match the card art and sheet.",
			"Design locks hold each part's colours (Characters > Design locks). Sheet looks, rules, references and notes always apply. Off: no design locks." ),
		new Limit( "weapons", "Weapons stay 1:1", "A character's weapon is never redesigned.",
			"Weapon colours are kept off armour and out of pictures without the weapon; Stamp weapon pastes the real one. Off: no weapon colour rules or warnings." ),
		new Limit( "ours", "Our characters only", "Character sheets are for Chaos Spells characters.",
			"Sheets and references come from the card library and your own design sheets. How the app is built; nothing to switch.", false ),
		new Limit( "local", "Everything stays on this PC", "No other site ever sees your characters or pictures.",
			"Painting, training, text finding and cut-outs all run here. The only internet use is downloading the software and models on Setup. Exception you choose: with Settings > Art model = Nano Banana, each picture's description, sheet words and reference pictures go to Google with your own API key, and the likeness check sends the new picture with those references.", false ),
		new Limit( "dragons", "Dragons look healthy", "Dragons are muscular and well-fed, never skinny or sickly.",
			"Dragons never get skinny, emaciated, visible ribs or thin limbs. Off: those words are not kept out." ),
	};

	/// <summary>Limits turned off in Settings (ids). Set whenever the settings are read, so the app and Claude agree.</summary>
	public static IReadOnlyCollection<string> Off { get; set; } = Array.Empty<string>();

	/// <summary>True unless the user turned this limit off (limits that can't be switched are always on).</summary>
	public static bool IsOn( string id ) =>
		All.FirstOrDefault( l => l.Id == id ) is not { Switchable: true } || !Off.Contains( id );

	/// <summary>Words that keep dragons healthy (dropped from "never" when that limit is off).</summary>
	public static readonly string[] DragonWords = { "skinny", "emaciated", "visible ribs", "thin limbs" };

	/// <summary>Always in the negative prompt, whatever the settings say.</summary>
	public const string AlwaysAvoid = "(nsfw, nude, naked, nipples, topless, exposed breasts, genitals:1.5)";

	/// <summary>Words that ask for nudity.</summary>
	/// <summary>
	/// Words that clearly ask for nudity, and nothing looser: "a strip of light", "bare stone", "stripped bark" or a
	/// dress name never trip it.
	/// </summary>
	internal static readonly Regex Nude = new( @"\b(naked|nude|nudes|nudity|topless|nsfw|unclothed|no clothes|without (any )?clothes|without (any )?clothing)\b", RegexOptions.IgnoreCase );
	static readonly Regex TextAsk = new( @"\b(text|caption|title|words|writing|written|letters|signature|signed|watermark|logo|username|name tag|label|sign that says|saying)\b", RegexOptions.IgnoreCase );
	static readonly Regex WeaponSwap = new( @"\b(different|new|other|another|bigger|smaller|red|blue|golden|gold|silver|white|black|glowing|flaming|curved|broken)\s+(sword|blade|greatsword|weapon|scythe|spear|axe|staff)\b|\b(gun|rifle|pistol|bow and arrow|katana|dagger|lance|hammer)\b", RegexOptions.IgnoreCase );
	static readonly Regex OtherSites = new( @"\b(upload|post it|share it|send it to|chatgpt|midjourney|civitai|kaggle|discord)\b", RegexOptions.IgnoreCase );

	/// <summary>
	/// Plain sentences naming each limit this description runs into and what the app will do instead. Empty when the
	/// request is painted as written.
	/// </summary>
	public static List<string> Notices( string description, IReadOnlyList<CharacterSheet> cast )
	{
		var list = new List<string>();
		var text = description ?? "";
		if ( text.Trim().Length == 0 )
			return list;
		cast ??= Array.Empty<CharacterSheet>();
		if ( Nude.IsMatch( text ) )
			list.Add( "No nude pictures: they will wear simple fitted clothes instead." );
		else if ( Directions.Read( text, cast ).Where( p => p.Value.OutfitRemovedOnly ).Select( p => cast.First( c => c.Id == p.Key ).Name ).ToList() is { Count: > 0 } bare )
			list.Add( $"Armour taken off means plain clothes underneath (never nude): {string.Join( ", ", bare )}." );
		if ( IsOn( "text" ) && TextAsk.IsMatch( text ) )
			list.Add( "No text in pictures: any writing, title or signature is kept out and repainted if it appears." );
		if ( IsOn( "weapons" ) && cast.Count > 0 && WeaponSwap.IsMatch( text ) )
			list.Add( "Weapons stay 1:1: a character keeps their own weapon. Say \"without her sword\" to leave it out." );
		if ( OtherSites.IsMatch( text ) )
			list.Add( "Everything stays on this PC: the app never sends pictures anywhere." );
		return list;
	}

	/// <summary>The full list as text (for Claude and the Settings page).</summary>
	public static string Describe() =>
		string.Join( "\n", All.Select( l => $"- {l.Name}{(IsOn( l.Id ) ? "" : " (TURNED OFF by the user)")}: {l.Rule} {l.What}" ) );
}
