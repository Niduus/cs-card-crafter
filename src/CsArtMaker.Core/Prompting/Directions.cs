// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.Json;
using System.Text.RegularExpressions;
using CsArtMaker.Characters;

namespace CsArtMaker.Prompting;

/// <summary>What a description changes about one character for this picture only.</summary>
public sealed class Changes
{
	/// <summary>Their armour/outfit is replaced or taken off.</summary>
	public bool Outfit { get; set; }
	/// <summary>The outfit is only taken off, with nothing new named: they wear plain underclothes.</summary>
	public bool OutfitRemovedOnly { get; set; }
	/// <summary>Their hairstyle changes (colour stays).</summary>
	public bool Hair { get; set; }
	/// <summary>They are shown without their weapon.</summary>
	public bool NoWeapon { get; set; }
	/// <summary>Their cape/cloak is part of the action (taken off, given, worn).</summary>
	public bool Cape { get; set; }
	/// <summary>The description's sentences about them.</summary>
	public List<string> Said { get; } = new();
	public bool Any => Outfit || Hair || NoWeapon || Cape;
}

/// <summary>
/// Reads plain directions in "What to make" ("remove Nyxara's armour", "put her in a white dress", "put her hair up",
/// "Yharim gives his cape to a sleeping Nyxara as a blanket") and changes, for that picture only, the parts of each
/// character's sheet the direction overrides. Everything else (face, hair colour, eyes, body, proportions) stays 1:1.
/// </summary>
public static class Directions
{
	static readonly string[] OutfitWords = { "armor", "armour", "dress", "gown", "outfit", "clothes", "clothing", "wearing", "wears", "robe", "suit", "kimono", "uniform", "bikini", "swimsuit", "shirt", "pajamas", "pyjamas", "nightgown", "casual", "undress" };
	static readonly string[] HairWords = { "hair", "ponytail", "bun", "braid", "pigtails", "twintails" };
	static readonly string[] CapeWords = { "cape", "cloak", "mantle" };
	static readonly string[] NoWeaponPhrases = { "without her sword", "without his sword", "without a sword", "without their sword", "no sword", "no weapon", "without a weapon", "without her weapon", "without his weapon", "without her scythe", "without his scythe", "unarmed", "sheathed", "puts down", "put down", "drops her sword", "drops his sword" };
	static readonly string[] ClothingLookWords = { "armour", "armor", "breastplate", "pauldron", "gauntlet", "boots", "boot", "gorget", "collar", "cuirass", "greaves", "plate", "cape", "cloak", "train", "skirt", "dress", "gown", "robe", "midriff", "corset", "helmet", "tabard", "coat", "sleeve", "glove", "belt", "gem at the throat" };
	static readonly string[] HairStyleWords = { "long", "short", "straight", "loose", "flowing", "bangs", "down", "bun", "ponytail", "braid", "tied", "high bun" };

	/// <summary>Interaction words: two or more characters doing something together, not just standing side by side.</summary>
	static readonly string[] ActionWords = { "giving", "gives", "give", "hands", "handing", "hug", "hugging", "embrace", "kiss", "kissing", "holding", "holds", "carry", "carrying", "over", "covering", "covers", "blanket", "sleeping", "asleep", "fighting", "fight", "duel", "clash", "against", "protecting", "protects", "behind", "lying", "sitting", "kneeling", "dancing", "leaning", "lap", "together", "with each other", "facing each other", "back to back" };

	/// <summary>Sentences (or clauses) of the description.</summary>
	static List<string> Sentences( string text ) =>
		Regex.Split( text ?? "", @"(?<=[.!?;\n])\s*" ).Select( s => s.Trim() ).Where( s => s.Length > 0 ).ToList();

	/// <summary>What the description changes for each character (by sheet id). "She/her/he/his" refer to the last named.</summary>
	public static Dictionary<string, Changes> Read( string description, IReadOnlyList<CharacterSheet> cast )
	{
		var result = cast.ToDictionary( c => c.Id, _ => new Changes() );
		// Weapons only when asked for: with no weapon or fighting word in the description, nobody holds one (and
		// none of its colour or glow shows).
		if ( !AsksForWeapon( description ) )
			foreach ( var ch in result.Values )
				ch.NoWeapon = true;
		if ( string.IsNullOrWhiteSpace( description ) || cast.Count == 0 )
			return result;
		CharacterSheet last = cast.Count == 1 ? cast[0] : null;
		foreach ( var sentence in Sentences( description ) )
		{
			var lower = sentence.ToLowerInvariant();
			var named = cast.Where( c => Names( c ).Any( n => Regex.IsMatch( lower, $@"(?<![\w]){Regex.Escape( n.ToLowerInvariant() )}(?![\w])" ) ) ).ToList();
			if ( named.Count == 0 && last is not null && Regex.IsMatch( lower, @"\b(she|her|hers|he|him|his|they|their)\b" ) )
				named.Add( last );
			// Nudity is never painted: whoever it is about (everyone, when nobody is named) wears plain clothes.
			if ( Limits.Nude.IsMatch( lower ) )
			{
				foreach ( var c in named.Count > 0 ? named : cast.ToList() )
				{
					result[c.Id].Outfit = true;
					result[c.Id].OutfitRemovedOnly = true;
					if ( !result[c.Id].Said.Contains( sentence ) )
						result[c.Id].Said.Add( sentence );
				}
				if ( named.Count == 0 )
					continue;
			}
			if ( named.Count == 0 )
				continue;
			foreach ( var c in named )
				result[c.Id].Said.Add( sentence );
			// Possessives decide whose thing changes: "Yharim removing his cape ... over Nyxara" changes Yharim's cape.
			int First( CharacterSheet c ) => Names( c ).Select( n => lower.IndexOf( n.ToLowerInvariant(), StringComparison.Ordinal ) ).Where( i => i >= 0 ).DefaultIfEmpty( int.MaxValue ).Min();
			var owner = named.Count == 1 ? named[0] : named.FirstOrDefault( c => Names( c ).Any( n => lower.Contains( n.ToLowerInvariant() + "'s " ) ) ) ?? named.OrderBy( First ).First();
			var ch = result[owner.Id];
			if ( !Limits.Nude.IsMatch( lower ) && OutfitWords.Any( w => Regex.IsMatch( lower, $@"\b{w}\b" ) ) && Regex.IsMatch( lower, @"\b(remove|removes|removing|without|take off|takes off|taking off|put (her|him|them) in|puts (her|him|them) in|in a|in an|wearing|wears|dressed|change|swap|replace|instead of|no armou?r|out of)\b" ) )
			{
				ch.Outfit = true;
				var newOutfit = Regex.IsMatch( lower, @"\b(dress|gown|outfit|clothes|clothing|robe|suit|kimono|uniform|bikini|swimsuit|shirt|pajamas|pyjamas|nightgown|casual|wearing|wears|dressed|put (her|him|them) in|in a|in an)\b" );
				ch.OutfitRemovedOnly = !newOutfit;
			}
			if ( HairWords.Any( w => Regex.IsMatch( lower, $@"\b{w}\b" ) ) && Regex.IsMatch( lower, @"\b(up|down|tied|ponytail|bun|braid|braided|short|cut|loose|let|put|pinned|pigtails|twintails|style)\b" )
				&& !SameHair( owner, lower ) )
				ch.Hair = true;
			if ( NoWeaponPhrases.Any( lower.Contains ) )
				ch.NoWeapon = true;
			// A face close-up has no room for the weapon: none of it (or its glow) belongs in the picture.
			if ( Regex.IsMatch( lower, @"\b(portrait|close-up|close up|closeup|headshot|face only|bust|her face|his face)\b" ) && !DesignLocks.WeaponWords.IsMatch( lower ) )
				ch.NoWeapon = true;
			if ( CapeWords.Any( w => Regex.IsMatch( lower, $@"\b{w}\b" ) ) )
				ch.Cape = true;
			last = named[^1];
		}
		return result;
	}

	/// <summary>
	/// True when the hairstyle the sentence asks for is the one they already have ("black hair in a high bun" for
	/// Luminous, whose sheet says high bun): nothing changes, so the sheet's style words stay.
	/// </summary>
	static bool SameHair( CharacterSheet sheet, string lower )
	{
		var hair = string.Join( " ", (sheet.Look ?? "").Split( ',' ).Where( p => p.ToLowerInvariant().Contains( "hair" ) ) ).ToLowerInvariant()
			+ " " + string.Join( " ", sheet.Notes.Where( n => n.Active ).Select( n => (n.AddWords ?? "").ToLowerInvariant() ) );
		var asked = new[] { "ponytail", "bun", "braid", "pigtails", "twintails", "short", "down" }.Where( w => Regex.IsMatch( lower, $@"\b{w}\b" ) ).ToList();
		return asked.Count > 0 && asked.All( w => Regex.IsMatch( hair, $@"\b{w}\b" ) );
	}

	static readonly Regex WeaponAsk = new( @"\b(armed|wield|wields|wielding|brandish|brandishing|slash|slashes|slashing|strike|strikes|striking|swing|swings|swinging|stab|stabbing|parry|fight|fights|fighting|battle|duel|dueling|duelling|clash|clashing|attack|attacking|weapon|weapons)\b", RegexOptions.IgnoreCase );

	/// <summary>True when the description names a weapon or an action that needs one.</summary>
	public static bool AsksForWeapon( string description ) =>
		!string.IsNullOrWhiteSpace( description ) && (DesignLocks.WeaponWords.IsMatch( description ) || WeaponAsk.IsMatch( description ));

	/// <summary>What keeps a weapon out of a picture that didn't ask for one.</summary>
	public const string NoWeaponAvoid = "(sword, blade, holding a sword, holding a weapon, weapon, spear, polearm, staff, scythe, glowing blade:1.5)";

	/// <summary>What a plain outfit means when armour is only taken off (tasteful, never nude).</summary>
	public const string PlainClothes = "wearing simple fitted black clothes, a sleeveless black top and black trousers";

	/// <summary>Armour words that must not reach the prompt when the armour is taken off (they would paint it back).</summary>
	public const string ArmourAvoid = "(armor, armour, breastplate, pauldrons, shoulder armor, gauntlets, metal plates, gorget, plate armor:1.4)";

	/// <summary>
	/// The description as the engine should read it: "remove Nyxara's armor" becomes what she wears instead, because
	/// the engine paints every word it reads ("armor" would bring the armour back).
	/// </summary>
	public static string Rewrite( string description, IReadOnlyList<CharacterSheet> cast )
	{
		if ( string.IsNullOrWhiteSpace( description ) )
			return description;
		var changes = Read( description, cast );
		var anyOutfit = changes.Values.Any( c => c.Outfit );
		if ( !anyOutfit )
		{
			// Nobody to dress (no characters): still never paint nudity.
			if ( !Limits.Nude.IsMatch( description ) )
				return description;
			var plain = Regex.Replace( Limits.Nude.Replace( description, "" ), @"\s{2,}", " " ).Trim().Trim( ',', '.', ' ' );
			return (plain.Length > 0 ? plain + ", " : "") + "fully clothed";
		}
		var parts = new List<string>();
		foreach ( var sentence in Sentences( description ) )
		{
			var t = Regex.Replace( sentence, @"\b(remove|removes|removing|take off|takes off|taking off|without|strip|strips|stripping)\s+(of\s+)?((\w+'s|her|his|their|the)\s+)?armou?r\b", "", RegexOptions.IgnoreCase );
			t = Regex.Replace( t, @"\b(instead of|out of|no)\s+((\w+'s|her|his|their|the)\s+)?armou?r\b", "", RegexOptions.IgnoreCase );
			t = Regex.Replace( t, @"\barmou?r\b", "", RegexOptions.IgnoreCase );
			t = Limits.Nude.Replace( t, "" );
			t = Regex.Replace( t, @"\s{2,}", " " ).Trim().Trim( ',', '.', ' ' );
			if ( !string.Equals( t, sentence.Trim().Trim( '.', ' ' ), StringComparison.Ordinal ) )
			{
				var who = cast.Where( c => changes[c.Id].OutfitRemovedOnly && changes[c.Id].Said.Contains( sentence ) ).Select( c => c.Name ).ToList();
				if ( who.Count > 0 )
					t = $"{(t.Length > 0 ? t + ", " : "")}{string.Join( " and ", who )} {PlainClothes}";
			}
			if ( t.Length > 0 )
				parts.Add( t );
		}
		return string.Join( ". ", parts );
	}

	/// <summary>True when the description has the characters doing something together (no side-by-side layout).</summary>
	public static bool IsInteraction( string description ) =>
		ActionWords.Any( w => Regex.IsMatch( (description ?? "").ToLowerInvariant(), $@"(?<![\w]){Regex.Escape( w )}(?![\w])" ) );

	/// <summary>
	/// A copy of the sheet for this picture: the parts the description overrides are taken out of the look, must and
	/// never lists (and the references that would bring them back), the rest is untouched.
	/// </summary>
	public static CharacterSheet Apply( CharacterSheet sheet, Changes ch )
	{
		if ( ch is null || !ch.Any )
			return sheet;
		var copy = JsonSerializer.Deserialize<CharacterSheet>( JsonSerializer.Serialize( sheet ) )!;
		var look = (copy.Look ?? "").Split( ',' ).Select( p => p.Trim() ).Where( p => p.Length > 0 ).ToList();
		bool Clothing( string p ) => ClothingLookWords.Any( w => p.ToLowerInvariant().Contains( w ) );
		bool Weapon( string p ) => DesignLocks.WeaponWords.IsMatch( p );
		if ( ch.Outfit )
		{
			look = look.Where( p => !Clothing( p ) ).ToList();
			copy.Must = copy.Must.Where( m => !Clothing( m ) || Weapon( m ) && !ch.NoWeapon ).ToList();
			// Rules about what they never wear no longer apply to a new outfit ("never a cape" with "give her a cape").
			copy.Never = copy.Never.Where( n => !Clothing( n ) ).ToList();
			// Body and face references only: full-body art would paint the armour back on.
			copy.Refs = copy.Refs.Where( r => Regex.IsMatch( (r.Shows ?? "").ToLowerInvariant(), @"\b(face|portrait|eye|head)\b" ) ).ToList();
			// A face picture at full pull turns every picture into a close-up portrait: keep it light.
			copy.RefStrength = Math.Min( copy.RefStrength <= 0 ? 0.6 : copy.RefStrength, 0.35 );
			copy.Never.Add( ArmourAvoid );
			copy.LoraWeight = Math.Min( copy.LoraWeight <= 0 ? 0.8 : copy.LoraWeight, 0.6 );
			copy.Notes = copy.Notes.Where( n => !Clothing( n.AddWords ?? "" ) ).ToList();
			if ( ch.OutfitRemovedOnly )
			{
				look.Add( "armour taken off, wearing simple fitted dark underclothes" );
				copy.Never.Add( "nude" );
				copy.Never.Add( "naked" );
			}
		}
		if ( ch.Hair )
		{
			look = look.Select( p =>
			{
				if ( !p.ToLowerInvariant().Contains( "hair" ) )
					return p;
				// Keep the colour words, drop length and style: "long straight silver-lavender hair" -> "silver-lavender hair".
				var words = p.Split( ' ' ).Where( w => !HairStyleWords.Contains( w.ToLowerInvariant().Trim( ',' ) ) );
				return string.Join( " ", words );
			} ).ToList();
			copy.Must = copy.Must.Where( m => !(m.ToLowerInvariant().Contains( "hair" ) && HairStyleWords.Any( w => m.ToLowerInvariant().Contains( w ) )) ).ToList();
			copy.Notes = copy.Notes.Where( n => !(n.AddWords ?? "").ToLowerInvariant().Contains( "hair" ) ).ToList();
		}
		if ( ch.NoWeapon )
		{
			look = look.Where( p => !Weapon( p ) ).ToList();
			copy.Must = copy.Must.Where( m => !Weapon( m ) ).ToList();
			// Weighted: a trained LoRA and card-art references both carry the weapon, so plain "sword" loses.
			copy.Never.Add( NoWeaponAvoid );
			copy.Must.Add( "(empty hands:1.2)" );
			// Its colours, glow and lightning stay out too (worked out from the full sheet, before the weapon is taken out).
			if ( DesignLocks.WeaponBleed( sheet, false ) is { Count: > 0 } bleed )
				copy.Never.Add( $"({string.Join( ", ", bleed )}:1.25)" );
			// Nothing of the weapon either: its references, notes and locks go too (its colours are kept out by DesignLocks).
			copy.Refs = copy.Refs.Where( r => !DesignLocks.WeaponWords.IsMatch( r.Shows ?? "" ) ).ToList();
			copy.Notes = copy.Notes.Where( n => !DesignLocks.WeaponWords.IsMatch( n.AddWords ?? "" ) ).ToList();
			copy.Locks = copy.Locks.Where( l => !DesignLocks.WeaponWords.IsMatch( l.Part ?? "" ) ).ToList();
		}
		if ( ch.Cape )
			copy.Never = copy.Never.Where( n => !CapeWords.Any( w => n.ToLowerInvariant().Contains( w ) ) ).ToList();
		copy.Look = string.Join( ", ", look );
		copy.WeaponHidden = ch.NoWeapon;
		return copy;
	}

	static readonly Regex FaceAsk = new( @"\b(face|faces|eyes|eye|smirk|smile|expression|portrait)\b", RegexOptions.IgnoreCase );
	static readonly Regex FaceLookWords = new( @"\b(face|eyes?|irises|smirk|smile|skin|lips|hair|bangs|freckles|complexion|woman|man|girl|boy)\b", RegexOptions.IgnoreCase );
	static readonly Regex FaceRefWords = new( @"\b(face|portrait|head)\b", RegexOptions.IgnoreCase );

	/// <summary>Never painted on a face: the armour's veins, plates and glow bleed onto skin without this.</summary>
	public const string FaceAvoid = "(armor on face, veins on face, cracks on skin, mask, glowing eyes, face paint:1.4)";

	/// <summary>True when a fix asks to repaint a face (or eyes/expression) rather than armour, hands or a weapon.</summary>
	public static bool IsFaceFix( string description ) =>
		!string.IsNullOrWhiteSpace( description ) && FaceAsk.IsMatch( description ) && !DesignLocks.WeaponWords.IsMatch( description );

	/// <summary>
	/// The sheet cut down to the face for a face repaint: only face, eye, skin and hair words, their locks, and
	/// their face/portrait references at a strong pull. Armour, weapon and outfit words would paint veins, plates or
	/// glow onto the skin, so they stay out.
	/// </summary>
	public static CharacterSheet FaceOnly( CharacterSheet sheet )
	{
		var copy = JsonSerializer.Deserialize<CharacterSheet>( JsonSerializer.Serialize( sheet ) )!;
		bool Clothing( string p ) => ClothingLookWords.Any( w => p.ToLowerInvariant().Contains( w ) ) || DesignLocks.WeaponWords.IsMatch( p ) || Regex.IsMatch( p, @"\b(veins?|crackle|steel|gem)\b", RegexOptions.IgnoreCase );
		copy.Look = string.Join( ", ", (copy.Look ?? "").Split( ',' ).Select( p => p.Trim() ).Where( p => p.Length > 0 && FaceLookWords.IsMatch( p ) && !Clothing( p ) ) );
		copy.Must = copy.Must.Where( m => FaceLookWords.IsMatch( m ) && !Clothing( m ) ).ToList();
		copy.Never = copy.Never.Where( n => !Clothing( n ) ).Append( FaceAvoid ).ToList();
		copy.Notes = copy.Notes.Where( n => !Clothing( n.AddWords ?? "" ) ).ToList();
		copy.Locks = DesignLocks.Effective( sheet ).Where( l => Regex.IsMatch( l.Part ?? "", @"\b(face|eyes?|hair|skin)\b", RegexOptions.IgnoreCase ) ).ToList();
		var faceRefs = copy.Refs.Where( r => FaceRefWords.IsMatch( r.Shows ?? "" ) && !DesignLocks.WeaponWords.IsMatch( r.Shows ?? "" ) ).ToList();
		if ( faceRefs.Count > 0 )
		{
			foreach ( var r in faceRefs )
				r.UseAsReference = true;
			copy.Refs = faceRefs;
			copy.RefStrength = Math.Max( copy.RefStrength, 0.9 );
		}
		copy.WeaponHidden = true;
		return copy;
	}

	static IEnumerable<string> Names( CharacterSheet c ) => new[] { c.Name }.Concat( c.Aliases ?? new() ).Where( n => !string.IsNullOrWhiteSpace( n ) );
}
