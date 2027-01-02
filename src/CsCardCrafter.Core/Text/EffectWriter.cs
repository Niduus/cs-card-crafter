// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.RegularExpressions;
using ChaosSpells.Cards;
using ChaosSpells.Rules;

namespace CsCardCrafter.Core.Text;

/// <summary>
/// Writes an effect's card text from its blocks, the way YGO Card Crafter suggests text, but in Chaos Spells wording
/// (oracle.md and the game's existing cards):
/// <list type="bullet">
/// <item>Combat: "Combat: 550 Ice damage and one -400 damage Mantle to target enemy; you gain one 1050 Shield." in one
/// sentence: what the target gets in one list, the rest after a semicolon or ", then".</item>
/// <item>Keyword: the ALWAYS blocks as keyword lines ("Lifesteal: 10%.").</item>
/// <item>Others: "[WHEN], [IF]: [COST]: [THEN]." ("When this card is sent to the Abyss, if your mastery is Death: you
/// draw 2."), with "You may" / "While this card is in your Abyss, you can" for effects you activate.</item>
/// </list>
/// </summary>
public static class EffectWriter
{
	static readonly string[] Connectors = { "then", "also", "finally" };

	public static string Write( CardDefinition card, CardEffect effect )
	{
		FillBlankChoices( card, effect );
		var text = CapitalAfterColons( WriteRaw( card, effect ) );
		// An option is printed as its own line ("1) Destroy all Amp boons on yourself: ...", Armaments of the Phoenix).
		if ( effect?.Section == EffectSection.Option && effect.Cost.Count > 0 && text.Length > 0 && char.IsLower( text[0] ) )
			text = char.ToUpperInvariant( text[0] ) + text[1..];
		// A blank left as "[name]" means this card's own name ('(Excluding "Replication")', game v0.8.477).
		return card is null || string.IsNullOrEmpty( card.Name ) ? text : text.Replace( "[name]", card.Name );
	}

	/// <summary>
	/// A "Choose one" (or a Coin Flip) with every option left blank takes the card's Option effects that no other choice prints, in
	/// order, written by the writer when their text is empty too (Goomie series, game v0.8.254). Before this it printed
	/// "Choose one —." and the options never linked to their Option effects.
	/// </summary>
	static void FillBlankChoices( CardDefinition card, CardEffect effect )
	{
		if ( card is null || effect is null || effect.Section == EffectSection.Option )
			return;
		foreach ( var choice in effect.Then.Where( o => o.Op == "OP_Choice" && ChaosSpells.Rules.Blocks.ChoiceBlock.Options( o ).Count == 0 ) )
		{
			var taken = card.Effects.SelectMany( e => e.Then ).Where( o => o.Op is "OP_Choice" or "OP_CallCoinFlip" && o != choice )
				.SelectMany( o => o.Params.Values ).Select( t => (t ?? "").Trim() ).ToHashSet();
			var free = card.Effects.Where( e => e.Section == EffectSection.Option ).ToList();
			foreach ( var option in free.Where( e => string.IsNullOrWhiteSpace( e.Text ) && e.HasOperations ) )
				option.Text = Write( card, option );
			var texts = free.Select( e => (e.Text ?? "").Trim() ).Where( t => t.Length > 0 && !taken.Contains( t ) ).Take( 4 ).ToList();
			for ( var i = 0; i < texts.Count; i++ )
				choice.Params[$"Option{i + 1}"] = texts[i];
		}
		// A Coin Flip with Correct and Incorrect both blank takes the next two free Option effects the same way
		// (Tri-Embraced cards, game v0.8.279): the first is Correct, the second Incorrect.
		foreach ( var flip in effect.Then.Where( o => o.Op == "OP_CallCoinFlip"
			&& string.IsNullOrWhiteSpace( o.Params.GetValueOrDefault( "Correct" ) ) && string.IsNullOrWhiteSpace( o.Params.GetValueOrDefault( "Incorrect" ) ) ) )
		{
			var taken = card.Effects.SelectMany( e => e.Then ).Where( o => o.Op is "OP_Choice" or "OP_CallCoinFlip" && o != flip )
				.SelectMany( o => o.Params.Values ).Select( t => (t ?? "").Trim() ).ToHashSet();
			var free = card.Effects.Where( e => e.Section == EffectSection.Option ).ToList();
			foreach ( var option in free.Where( e => string.IsNullOrWhiteSpace( e.Text ) && e.HasOperations ) )
				option.Text = Write( card, option );
			var texts = free.Select( e => (e.Text ?? "").Trim() ).Where( t => t.Length > 0 && !taken.Contains( t ) ).Take( 2 ).ToList();
			if ( texts.Count == 2 )
			{
				flip.Params["Correct"] = texts[0];
				flip.Params["Incorrect"] = texts[1];
			}
		}
	}

	/// <summary>
	/// The word after a colon always starts with a capital (Niduus 2026-12-03): "When this card Thaws: Give ...",
	/// "...: You gain 2 Mends", "Reward:</color></b> You gain ...". Numbers ("Combat: 700") are left as they are.
	/// </summary>
	public static string CapitalAfterColons( string text ) =>
		Regex.Replace( text ?? "", @"(:(?:</color></b>)?[ \t]+)([a-z])", m => m.Groups[1].Value + char.ToUpperInvariant( m.Groups[2].Value[0] ) );

	static string WriteRaw( CardDefinition card, CardEffect effect )
	{
		if ( effect is null )
			return "";
		return effect.Section switch
		{
			EffectSection.Combat => Combat( card, effect ),
			EffectSection.Keyword => KeywordList( effect.Always ),
			// "This card is Crimson and Life." (Kitharas Hart), "This card is Embraced and Light." (The All-Inspiring
			// Nyxara): a Considered line with no blocks names the card's two Masteries from its Card tab.
			// When the card also has a "Considered" block line, the two join in one sentence (Niduus, 2026-11-28):
			// 'This card is also a "Knight" card, and is Embraced and Light.', and this blockless line writes nothing.
			EffectSection.Considered when !effect.HasOperations && DuoLine( card ) is { Length: > 0 } duo =>
				card.Effects.Any( e => e.Section == EffectSection.Considered && e.HasOperations ) ? "" : duo,
			EffectSection.Considered when DuoLine( card ) is { Length: > 0 } duo => JoinConsidered( AlsoNamed( effect ) ?? Activated( card, effect ), duo ),
			// 'This card is also a "Knight" and "Ruler" card.' (Wyntr / Cyndr, game v0.8.261): two names in one sentence.
			EffectSection.Considered when AlsoNamed( effect ) is { } named => named,
			_ when IsInnate( effect ) => Innate( effect ),
			_ when IsLasting( effect ) => Lasting( card, effect ),
			_ => Limited( effect, Activated( card, effect ) ),
		};
	}

	/// <summary>
	/// 'This card is also a "Knight" and "Ruler" card.' for a Considered line of two or more Considered-name blocks and
	/// nothing else (Niduus 2026-12-06, Wyntr the Twin of Bravery), else null.
	/// </summary>
	static string AlsoNamed( CardEffect effect )
	{
		if ( effect.Always.Count < 2 || effect.Always.Any( o => o.Op != "OP_ConsideredNamed" ) || effect.When.Count + effect.If.Count + effect.Cost.Count + effect.Then.Count > 0 )
			return null;
		var names = effect.Always.Select( o => BlockRegistry.Get( o.Op )?.Value( o, "Name" ) ).Where( n => n is { Length: > 0 } ).Select( n => $"\"{n}\"" ).ToList();
		return names.Count < 2 ? null : $"This card is also a {Series( names )} card.";
	}

	/// <summary>
	/// Two "This card is ..." statements as one sentence: 'This card is also a "Knight" card.' and 'This card is Embraced
	/// and Light.' print 'This card is also a "Knight" card, and is Embraced and Light.' (Niduus, 2026-11-28).
	/// </summary>
	public static string JoinConsidered( string first, string second )
	{
		const string lead = "This card is ";
		first = (first ?? "").Trim();
		second = (second ?? "").Trim();
		if ( first.Length == 0 || second.Length == 0 )
			return first.Length == 0 ? second : first;
		var rest = second.StartsWith( lead, StringComparison.Ordinal ) ? "is " + second[lead.Length..] : second;
		return first.TrimEnd( '.', ' ' ) + ", and " + rest.TrimEnd( '.', ' ' ) + ".";
	}

	/// <summary>"This card is Embraced and Light." for a card with two Masteries (Light is "Sun" in the data), else empty.</summary>
	public static string DuoLine( CardDefinition card )
	{
		var duo = card?.DuoMasteries.Where( m => !string.IsNullOrWhiteSpace( m ) ).Select( m => Masteries.Get( m ).Name ).Distinct().ToList();
		// "This card is Embraced, Ice and Fire." (Family United: Unbreakable Vow, Niduus 2026-12-19): three or more too.
		return duo is { Count: 2 } ? $"This card is {duo[0]} and {duo[1]}."
			: duo is { Count: > 2 } ? $"This card is {string.Join( ", ", duo.Take( duo.Count - 1 ) )} and {duo[^1]}." : "";
	}

	/// <summary>"Once per turn", "Once per round", "Once per Conflict", or empty for an effect with no once-per limit.</summary>
	public static string Limit( CardEffect effect ) => effect.Usage switch
	{
		EffectUsage.OncePerTurn => "Once per turn",
		EffectUsage.OncePerRound => "Once per round",
		EffectUsage.OncePerConflict => "Once per Conflict",
		_ => "",
	};

	/// <summary>
	/// Once-per limits go on the card's end note, "You can only activate this card's Aura and Abyss effects once per
	/// turn." (Niduus, 2026-11-21), not in front of each effect; see <see cref="UsageLine"/>. A limit shared by name
	/// (one "Spawn" card per round) stays its own line.
	/// </summary>
	static string Limited( CardEffect effect, string text ) => text;

	/// <summary>
	/// The card's Combat line (card-description-revamps A1, 2026-11-20): its Combat value and target from the Card tab,
	/// then the THEN blocks. Everything the Combat's target also gets joins one list ("Combat: 550 Ice damage and one -400
	/// damage Mantle to target enemy"), a crowd control on them follows ("and Stun them for 1 round"), and the rest comes
	/// after a semicolon (or ", then" when nothing joined the list): "; you gain one 1050 Shield". ALWAYS combat blocks
	/// shape it: a Combat Mastery or True Damage replaces the damage word ("0 True Damage to target enemy"), "+N per ..."
	/// bonuses share one bracket ("(+100 per "Knight" card ... and +800 per ...)"), and an "(X = ...)" note ends the line.
	/// </summary>
	static string Combat( CardDefinition card, CardEffect effect )
	{
		var mastery = CombatMastery( card ) is { Length: > 0 } m ? m + " " : "";
		var damage = mastery + "damage";
		var bonuses = new List<string>();
		var inline = "";
		var notes = new List<string>();
		var combatNotes = new List<string>();
		var also = "";
		// "420 Light, 420 Masterless, 420 Embraced, 420 Ice and 420 Fire damage" (Family United: Unbreakable Vow, game
		// v0.8.388): more than one extra part reads as one list sharing the word "damage".
		var alsoParts = new List<(string Amount, string Kind)>();
		var gapX = false;
		var instead = false;
		foreach ( var op in effect.Always )
		{
			var bonus = OracleText.Of( op );
			if ( op.Op == "OP_TrueCombat" )
				damage = "True Damage";
			// "; if Enhanced, to all enemies instead" (Kitharas Libra), '; if you control a "Nyxara" card, it hits all enemies
			// instead' (Wyntr the Twin of Bravery, game v0.8.261): a clause of its own, and what follows starts a sentence.
			else if ( op.Op is "OP_HitsAllIfEnhanced" or "OP_HitsAllIfControl" && bonus.Length > 0 )
			{
				inline += "; " + bonus.TrimStart( ';', ' ' );
				instead = true;
			}
			// "Combat: 400 Embraced damage and 600 Light damage to target enemy" (The All-Inspiring Nyxara, game v0.8.68).
			else if ( op.Op == ChaosSpells.Rules.Blocks.CombatAlsoBlock.OpId && BlockRegistry.Get( op.Op ) is { } second )
			{
				also = $"{second.Value( op, "Amount" )} {(Masteries.Get( second.Value( op, "Mastery" ) ).Name is var kind && kind != Masteries.Masterless ? kind + " " : "")}damage";
				alsoParts.Add( (second.Value( op, "Amount" ), Masteries.Get( second.Value( op, "Mastery" ) ).Name) );
			}
			else if ( op.Op == "OP_CombatMastery" && BlockRegistry.Get( op.Op )?.Value( op, "Mastery" ) is { Length: > 0 } own )
				damage = (own == "Sun" ? "Light" : own) + " damage";
			// "Combat: 0 Declared Mastery damage" (The Loyal Phoenix, game v0.8.456): it hits as the Mastery it Declared.
			else if ( op.Op == ChaosSpells.Rules.Blocks.CombatDeclaredMasteryBlock.OpId )
				damage = "Declared Mastery damage";
			else if ( bonus.Length == 0 )
				continue;
			// A Combat of 0 that is all X reads "X Crimson damage to target enemy (X = difference in HP ...)" (Ahziael, game v0.8.159).
			else if ( bonus.StartsWith( "+X (", StringComparison.Ordinal ) && (card?.Combat ?? "").Trim() is "" or "0" )
			{
				gapX = true;
				inline = " (" + bonus[4..].TrimEnd( ')' ) + ")" + inline;
			}
			else if ( bonus.StartsWith( "+X (", StringComparison.Ordinal ) )
				bonuses.Add( "+X. " + bonus[4..].TrimEnd( ')' ) );
			else if ( bonus.StartsWith( '+' ) )
				bonuses.Add( bonus );
			else if ( bonus.StartsWith( "(X =", StringComparison.Ordinal ) )
				combatNotes.Add( bonus.TrimEnd( '.' ) );
			else
				inline += bonus.StartsWith( '(' ) ? " " + bonus : ", " + bonus;
		}
		var who = card?.CombatTarget switch
		{
			ChaosSpells.Cards.CombatTarget.Self => Who.You,
			ChaosSpells.Cards.CombatTarget.Enemies => Who.AllEnemies,
			ChaosSpells.Cards.CombatTarget.Ally => Who.TargetAlly,
			ChaosSpells.Cards.CombatTarget.Friends => Who.Allies,
			_ => Who.TargetEnemy,
		};
		var target = who == Who.You ? "yourself" : who;
		// "Combat: X ... (X = 500 + the damage this card's Guard took since your last turn)" (Shaang, game v0.8.160).
		var value = gapX || string.IsNullOrWhiteSpace( card?.Combat ) || card.Combat.Trim() == "0" && combatNotes.Any( n => n.StartsWith( "(X =" ) ) ? "X" : card.Combat.Trim();

		// What the Combat's own target also gets, and crowd control on them.
		var list = new List<string> { $"{value} {damage}" };
		if ( alsoParts.Count > 1 && damage.EndsWith( " damage", StringComparison.Ordinal ) && damage != "True Damage" )
		{
			var all = new List<string> { $"{value} {damage[..^" damage".Length]}" }.Concat( alsoParts.Select( p => $"{p.Amount} {p.Kind}" ) ).ToList();
			list[0] = string.Join( ", ", all.Take( all.Count - 1 ) ) + " and " + all[^1] + " damage";
		}
		else if ( also.Length > 0 )
			list.Add( also );
		var controls = new List<string>();
		var rest = new List<OperationBlock>();
		var gated = false;
		foreach ( var op in effect.Then )
		{
			// After a gate ("if Crescendo counted 4 or more cards:", game v0.8.164) everything reads in its own sentence.
			gated |= OracleText.Of( op ).TrimEnd().EndsWith( ':' );
			if ( gated )
				rest.Add( op );
			else if ( who != Who.You && OracleText.ItemWho( op ) == who && OracleText.Item( op ) is { Length: > 0 } item )
				list.Add( item );
			else if ( who != Who.You && op.Op == "OP_ApplyCrowdControl" && BlockRegistry.Get( op.Op )?.Value( op, "Who" ) == who )
				controls.Add( OracleText.CrowdControlOn( op, "them" ) );
			else
				rest.Add( op );
		}
		// An Overtime that grows with the defender's mana names its X at the end: "(X = 25 per Light Mana they have)".
		for ( var i = 1; i < list.Count; i++ )
		{
			var x = Regex.Match( list[i], @" (\(X = [^)]*\))$" );
			if ( !x.Success )
				continue;
			notes.Add( x.Groups[1].Value );
			list[i] = list[i][..x.Index];
		}
		// Bonuses and the X note sit on the damage: after it when other things join the list ("800 Fire damage (x2 if
		// their Mastery is Fire) and one 350 Trap to target enemy"), else after the target.
		var shape = (bonuses.Count > 0 ? " (" + JoinBonuses( bonuses ) + ")" : "") + inline;
		foreach ( var x in combatNotes )
			shape += " " + x;
		if ( list.Count > 1 )
			list[0] += shape;
		var text = $"Combat: {Series( list )} to {target}";
		if ( list.Count == 1 )
			text += shape;
		// "and Stun them for 1 round" ("..., and Stun them" when the list already has an "and").
		foreach ( var control in controls )
			text += (list.Count > 1 ? ", and " : " and ") + control;
		var then = Rest( rest );
		if ( then.Length > 0 && instead && !then.StartsWith( ". " ) )
			text += ", then " + then;
		else if ( then.Length > 0 )
			text += then.StartsWith( ". " ) || then.StartsWith( "; " ) ? then : (list.Count > 1 || controls.Count > 0 ? "; " : ", then ") + then;
		text = Finish( text );
		return notes.Count > 0 ? Finish( text.TrimEnd( '.' ) + " " + string.Join( " ", notes ) ) : text;
	}

	/// <summary>A gate written in lower case ("if it dealt damage:"): it reads on inside the sentence instead of opening one.</summary>
	static bool InlineGate( string text ) => text.StartsWith( "if ", StringComparison.Ordinal ) && text.EndsWith( ':' );

	/// <summary>"a", "a and b", "a, b and c".</summary>
	static string Series( IReadOnlyList<string> parts ) =>
		parts.Count == 1 ? parts[0] : string.Join( ", ", parts.Take( parts.Count - 1 ) ) + " and " + parts[^1];

	/// <summary>
	/// The Combat's other THEN blocks, joined with ", then": boons for one player share one list ("you gain one 400 Shield
	/// and one 300 damage Blade", "give one -560 damage Mantle and one 560 Trap to all enemies"). A gate ("If your Mastery
	/// is Fire or Life:"), a boon under an HP condition or a block that opens its own sentence starts a new sentence
	/// (the result then starts with ". ").
	/// </summary>
	static string Rest( List<OperationBlock> blocks )
	{
		var parts = new List<(string Text, bool Own)>();
		for ( var i = 0; i < blocks.Count; i++ )
		{
			var op = blocks[i];
			var who = OracleText.ItemWho( op );
			var item = OracleText.Item( op );
			var plain = OracleText.Of( op );
			if ( who.Length > 0 && item.Length > 0 && !(op.Op == "OP_GiveOverTime" && plain.StartsWith( "Give" ) && who is Who.You or Who.Allies) )
			{
				var items = new List<string> { item };
				while ( i + 1 < blocks.Count && OracleText.ItemWho( blocks[i + 1] ) == who && OracleText.Item( blocks[i + 1] ) is { Length: > 0 } next )
				{
					items.Add( next );
					i++;
				}
				var gains = who is Who.You or Who.Allies or Who.Everyone;
				var verb = who is Who.Everyone ? "gains" : "gain";
				parts.Add( (gains ? $"{(who == Who.You ? "you" : who)} {verb} {Series( items )}" : $"give {Series( items )} to {who}", false) );
				continue;
			}
			if ( plain.Length == 0 )
				continue;
			// A lower-case gate ("if it dealt damage:", "if Crescendo counted 5 or more cards:") reads on in the same sentence:
			// "Combat: 400 damage to target enemy, then if it dealt damage, you gain 1 Darkness Mana" (Ashen Lantern, game v0.8.219).
			var own = plain.EndsWith( ':' ) && !InlineGate( plain ) || plain.StartsWith( "If ", StringComparison.Ordinal ) || plain.StartsWith( "Then, ", StringComparison.Ordinal );
			parts.Add( (plain, own) );
		}
		var text = "";
		var gated = false;
		for ( var i = 0; i < parts.Count; i++ )
		{
			var (part, own) = parts[i];
			// Wording audit (Niduus 2026-12-09): one effect, one sentence. A gate or "If ..." after the Combat reads on:
			// "...to all enemies; if your Mastery is Fire or Life, Allies gain ...", "..., then if ...".
			if ( own && part.StartsWith( "Then, ", StringComparison.Ordinal ) )
				text += ", then " + part["Then, ".Length..];
			else if ( own && part.EndsWith( ':' ) )
			{
				text += "; " + Lower( part.TrimEnd( ':' ) ) + ",";
				gated = true;
				continue;
			}
			else if ( own )
				text += "; " + Lower( part );
			else if ( gated )
			{
				text += " " + OracleText.Continue( part );
				gated = false;
			}
			else if ( InlineGate( part ) )
				text += (i == 0 ? "" : ", then ") + part.TrimEnd( ':' ) + ",";
			else if ( i > 0 && parts[i - 1].Text.EndsWith( ':' ) )
				text += " " + AfterColon( part );
			else
				text += (i == 0 ? "" : ", then ") + OracleText.Continue( part );
		}
		return text;
	}

	/// <summary>
	/// The Mastery a card's Combat hits in: its own, or for Duo cards the secondary Duo Mastery (the game's
	/// DuoMasteryRules). Empty for Masterless and unknown Masteries.
	/// </summary>
	public static string CombatMastery( CardDefinition card )
	{
		if ( card is null )
			return "";
		var name = card.DuoMasteries.Count > 0 ? card.DuoMasteries[^1] : card.Mastery;
		// Cards of no set Mastery hit in their caster's: "0 Mastery damage" (the Kitharas cards).
		if ( name == "Mastery" )
			return "Mastery";
		var info = Masteries.Get( name );
		return info.Name == Masteries.Masterless ? "" : info.Name;
	}

	/// <summary>
	/// An innate condition: a card-wide "Activate only if ..." line built from IF blocks alone (no WHEN, COST or THEN).
	/// If it doesn't hold, the card can't be activated (Niduus, 2026-10-29: Second Breath's "Activate only if this card has
	/// 1 or more Spirit activations"). It sits in the Important Tag section and prints first.
	/// </summary>
	public static bool IsInnate( CardEffect effect ) =>
		effect.Section == EffectSection.ImportantTag && effect.If.Count > 0 && effect.When.Count + effect.Cost.Count + effect.Then.Count == 0;

	static string Innate( CardEffect effect )
	{
		var conditions = effect.If.Select( OracleText.Of ).Where( t => t.Length > 0 )
			.Select( t => System.Text.RegularExpressions.Regex.Replace( Condition( t ), "^(if|If) ", "" ) ).ToList();
		return conditions.Count == 0 ? "" : Finish( "Activate only if " + string.Join( " and ", conditions ) );
	}

	/// <summary>An effect made of ALWAYS blocks only: it holds while the card is where its section says.</summary>
	static bool IsLasting( CardEffect effect ) =>
		effect.Always.Count > 0 && effect.When.Count + effect.If.Count + effect.Cost.Count + effect.Then.Count == 0
		&& effect.Section is EffectSection.Field or EffectSection.Battlefield or EffectSection.Abyss or EffectSection.Void;

	/// <summary>
	/// "While this card is on the field, all non-"Kitharas" cards you control cannot ...": a lasting effect says where it
	/// holds, as printed cards do. Domains and Auras only ever work on the field, so theirs print bare ("You gain 50
	/// Fire passive damage."). A block that already sets its own timing ("While you control this card, ...") keeps it.
	/// </summary>
	static string Lasting( CardDefinition card, CardEffect effect )
	{
		var texts = JoinGrants( effect.Always.Select( OracleText.Of ).Where( t => t.Length > 0 ).ToList() );
		if ( texts.Count == 0 )
			return "";
		var bare = effect.Section == EffectSection.Field && card?.Types.Any( t => t is "Domain" or "PositiveAura" or "NegativeAura" or "Aura" ) == true;
		// "This card gains additional Masteries ..." is fixed at the Fusion Cast, not something that holds on the field.
		// A card rule that names its own subject ("This card can not declare Combat the turn it was Fusion Cast") prints bare.
		if ( bare || texts[0].StartsWith( "While ", StringComparison.OrdinalIgnoreCase ) || texts[0].StartsWith( "This card gains additional Masteries" )
			|| texts[0].StartsWith( "This card can", StringComparison.Ordinal ) || texts[0].StartsWith( "Its ", StringComparison.Ordinal )
			// Ahziael (game v0.8.159): "Only these two effects can put this card on the field", "This card gains its attachments' ...".
			|| texts[0].StartsWith( "Only these", StringComparison.Ordinal ) || texts[0].StartsWith( "This card gains its attachments'", StringComparison.Ordinal ) )
			return Sentences( effect.Always );
		var where = effect.Section switch
		{
			EffectSection.Field => "on the field",
			// Only while the card itself is out, not attached (Niduus, 2026-11-22).
			EffectSection.Battlefield => "on the Battlefield",
			_ => $"in the {effect.Section}",
		};
		var first = Finish( $"While this card is {where}, {OracleText.Continue( LowerFirst( texts[0] ) )}" );
		return Statements( new[] { first.TrimEnd( '.' ) }.Concat( texts.Skip( 1 ) ).ToList() );
	}

	/// <summary>
	/// Lasting statements of one effect as one sentence (wording audit, Niduus 2026-12-09: a period ends an effect):
	/// "You gain 50 Ice passive damage, and you take 50 extra damage from Fire."
	/// </summary>
	static string Statements( List<string> texts )
	{
		texts = texts.Where( t => t.Length > 0 ).Select( t => t.Trim().TrimEnd( '.' ) ).ToList();
		if ( texts.Count == 0 )
			return "";
		var first = OracleText.Capitalize( texts[0] );
		// "This card can only be Evade Cast, and can not be Cast or Activated while "Alluria" is on the field" (Darkness,
		// game v0.8.530): a statement about this card again drops its repeated subject.
		const string self = "This card ";
		var rest = texts.Skip( 1 ).Select( t => first.StartsWith( self, StringComparison.Ordinal ) && t.StartsWith( self, StringComparison.Ordinal ) ? t[self.Length..] : LowerStatement( t ) ).ToList();
		if ( rest.Count == 0 )
			return Finish( first );
		return Finish( first + ", " + string.Join( ", ", rest.Take( rest.Count - 1 ) ) + (rest.Count > 1 ? ", " : "") + "and " + rest[^1] );
	}

	static string LowerStatement( string text )
	{
		var first = text.Split( ' ', 2 )[0];
		// "..., and while 1 or more "The Loyal Phoenix" is on the Battlefield, ..." (Phoenix Domain, Niduus 2026-12-31).
		return first is "You" or "Only" or "All" or "Your" or "If" or "Its" or "It" or "Cards" or "Attachments" or "This" or "While"
			? char.ToLowerInvariant( text[0] ) + text[1..] : text;
	}

	/// <summary>
	/// Grants to the same cards read as one sentence (Niduus, 2026-11-28: join statements): ""Kitharas" cards you control
	/// gain Anchored" + "... gain Frontline 2" reads "... gain Anchored and Frontline 2" (Kitharas Lamia, game v0.8.139).
	/// </summary>
	static List<string> JoinGrants( List<string> texts )
	{
		var joined = new List<string>();
		foreach ( var text in texts )
		{
			var at = text.LastIndexOf( " gain ", StringComparison.Ordinal );
			var prev = joined.Count > 0 ? joined[^1] : null;
			var prevAt = prev?.LastIndexOf( " gain ", StringComparison.Ordinal ) ?? -1;
			if ( at > 0 && prevAt > 0 && prev[..prevAt] == text[..at] )
				joined[^1] = prev.Replace( " and ", ", " ) + " and " + text[(at + 6)..];
			else
				joined.Add( text );
		}
		return joined;
	}

	/// <summary>Lower-cases a leading "You"/"Only"/"All" so the clause reads on after a comma; names and keywords keep theirs.</summary>
	static string LowerFirst( string text )
	{
		var first = text.Split( ' ', 2 )[0];
		// "While this card is on the Battlefield, when a "Nyxara" card you control would leave the field ..." (Yharim the
		// Fallen, game v0.8.404).
		return first is "You" or "Only" or "All" or "Your" or "If" or "When" or "Whenever" ? char.ToLowerInvariant( text[0] ) + text[1..] : text;
	}

	/// <summary>An effect that starts on an event or that the player activates: lead, conditions, cost, then what it does.</summary>
	static string Activated( CardDefinition card, CardEffect effect )
	{
		// 'Exclusive Fusion Cast: Fusion Cast this card from your hand, using 1 "Chaos Dragon" card and 2 or more "Knight"
		// cards ...' (Family United: Unbreakable Vow, game v0.8.388): the game's own words, no "You can" in front.
		if ( effect.Then.Count == 1 && effect.Then[0].Op == "OP_FusionCastSelf" && effect.Cost.Count == 0
			&& OracleText.Of( effect.Then[0] ) is var exclusive && exclusive.StartsWith( "Exclusive Fusion Cast: Fusion Cast", StringComparison.Ordinal ) )
			return Finish( exclusive );
		// "After this card attacks, you can detach 1 attachment from this card: It can attack again during your next Battle
		// Stage, and it permanently loses one of its Combat damage types. Choose one — 1) 420 Light damage ..." (Family
		// United: Unbreakable Vow, game v0.8.388). Since v0.8.389 it has no choice: "...and it permanently loses the first
		// damage type left in its Combat."
		if ( effect.If.Count == 1 && effect.If[0].Op == ChaosSpells.Rules.Blocks.IfThisAttackedBlock.OpId && effect.When.Any( w => w.Op == "OP_Activate" ) )
		{
			var paid = string.Join( " and ", effect.Cost.Select( c => OracleText.Continue( OracleText.Of( c ).TrimEnd( ':' ) ) ).Where( t => t.Length > 0 ) );
			var steps = new List<string>();
			string choose = null;
			foreach ( var op in effect.Then )
			{
				if ( op.Op == "OP_Choice" && card is not null && ChaosSpells.Rules.Blocks.ChoiceBlock.Options( op ) is var options
					&& options.All( o => card.Effects.FirstOrDefault( e => e.Section == EffectSection.Option && e.Text == o ) is { } branch
						&& branch.Then.Count > 0 && branch.Then.All( t => t.Op == ChaosSpells.Rules.Blocks.LoseCombatPartBlock.OpId ) ) )
				{
					steps.Add( "it permanently loses one of its Combat damage types" );
					choose = OracleText.Of( op );
				}
				else if ( OracleText.Of( op ) is { Length: > 0 } step )
					steps.Add( OracleText.Continue( step.TrimEnd( '.' ) ) );
			}
			var did = string.Join( ", and ", steps );
			var said = $"After this card attacks, {(paid.Length > 0 ? "you can " + paid + ": " : "")}{OracleText.Capitalize( did )}";
			return Finish( choose is null ? said : said + ". " + choose );
		}
		// "You can Enhance Cast this card by tributing 3 of your Shields." (Darkness Enhanced, game v0.8.164): boons pay for it.
		if ( effect.Then.Count == 1 && effect.Then[0].Op == "OP_EnhanceCast" && effect.Cost.FirstOrDefault( c => c.Op == "OP_TributeBoons" ) is { } boons )
			return Finish( "You can Enhance Cast this card by " + BlockRegistry.Get( boons.Op ).Text( boons ) );
		if ( effect.Then.Count == 1 && effect.Then[0].Op == "OP_EnhanceCast" )
			return Finish( "You can " + OracleText.Of( effect.Then[0] ) );
		// The Oath line (game v0.8.164): "Oath: ...", "Reward: ..." and "Break: ..." each on their own line, in their own colour.
		if ( effect.Then.FirstOrDefault( o => o.Op == "OP_Oath" ) is { } oath )
			return OathLine( oath, card );
		// "While this card Haunts an enemy, whenever they Cast a card, they take ..." (game v0.8.164): the Haunt leads.
		if ( effect.If.Any( o => o.Op == "OP_IfHaunting" ) )
			return Haunting( card, effect );
		// 'While this card is Frozen, "Yharon" cards you control can not be destroyed by enemy card effects.' (Wyntr the
		// Twin of Bravery, game v0.8.261): a lasting rule that holds only while the card is Frozen.
		if ( effect.If.Count == 1 && effect.If[0].Op == "OP_IfFrozen" && effect.When.Count == 0 && effect.Then.Count == 0 && effect.Always.Count > 0 )
		{
			var rules = effect.Always.Select( OracleText.Of ).Where( t => t.Length > 0 ).ToList();
			if ( rules.Count > 0 )
				return string.Join( " ", new[] { Finish( "While this card is Frozen, " + OracleText.Continue( LowerFirst( rules[0] ) ) ) }.Concat( rules.Skip( 1 ).Select( t => Finish( OracleText.Capitalize( t ) ) ) ) );
		}
		// "While this card is Frozen, at the start of your turn, you gain one 200 Shield." (Permafrost Bastion).
		if ( effect.If.Any( o => o.Op == "OP_IfFrozen" ) && effect.When.Count > 0 )
		{
			var rest = new CardEffect { Section = EffectSection.Hand, When = effect.When, If = effect.If.Where( o => o.Op != "OP_IfFrozen" ).ToList(), Cost = effect.Cost, Then = effect.Then, Always = effect.Always };
			var said = Activated( card, rest ).TrimEnd( '.' );
			return Finish( "While this card is Frozen, " + LowerWhen( said ).Replace( ": ", ", ", StringComparison.Ordinal ) );
		}

		// 'Exclusive Fusion Cast: Reveal this card in your hand and Void 1 "Sirius", 1 "Solstice" and 1 "Selene" card from
		// your hand, field and/or Abyss, Fusion Cast this card.' (Galacticus Trio, the Astral Dragon, game v0.8.160): an
		// Exclusive Fusion Cast with no materials names what it pays after the reveal.
		if ( effect.Then.Count == 1 && effect.Then[0].Op == "OP_FusionCastSelf" && effect.Cost.Count > 0
			&& BlockRegistry.Get( "OP_FusionCastSelf" ) is { } fuse && fuse.Value( effect.Then[0], "Exclusive" ) == "true"
			&& fuse.Text( effect.Then[0] ) is var fusion && fusion.EndsWith( "Reveal this card in your hand, Fusion Cast this card", StringComparison.Ordinal ) )
		{
			var paid = string.Join( " and ", effect.Cost.Select( c => OracleText.Continue( OracleText.Of( c ).TrimEnd( ':' ) ) ).Where( t => t.Length > 0 ) );
			return Finish( fusion.Replace( "in your hand, Fusion Cast", $"in your hand and {paid}, Fusion Cast" ) );
		}

		var when = effect.When.Where( w => w.Op != "OP_Activate" ).Select( w => OracleText.Of( w ).TrimEnd( ':' ) ).Where( t => t.Length > 0 ).ToList();
		var activated = effect.When.Any( w => w.Op == "OP_Activate" );
		var costs = effect.Cost.Select( c => OracleText.Of( c ).TrimEnd( ':' ) ).Where( t => t.Length > 0 ).ToList();

		// A condition on the card the trigger is about joins the trigger: "If this card is tributed from your hand or
		// field and is in your Abyss" (Niduus, 2026-11-04), "If another card of yours is tributed and that card is in ...".
		var ifs = effect.If.ToList();
		var lead = string.Join( " or ", when );
		if ( when.Count == 1 && !activated )
		{
			var subject = TriggerSubject( effect.When.First( w => w.Op != "OP_Activate" ) );
			foreach ( var op in ifs.Where( op => op.Op == "OP_IfCardIsIn" ).ToList() )
			{
				var block = BlockRegistry.Get( op.Op );
				var which = block.Value( op, "Card" );
				var rest = Regex.Replace( OracleText.Of( op ), "^if " + Regex.Escape( which ) + " ", "" );
				lead += which == subject ? " and " + rest : $" and {which} {rest}";
				ifs.Remove( op );
			}
		}
		// "During the End Stage of the turn this card was Fusion Cast" (Kitharas Consumer): the condition names the turn.
		if ( effect.When.Count == 1 && effect.When[0].Op == "OP_WhenTurnEnds" && ifs.FirstOrDefault( op => op.Op == "OP_IfFusionCastThisTurn" ) is { } castTurn )
		{
			lead = "During the End Stage of the turn this card was Fusion Cast";
			ifs.Remove( castTurn );
			when.Clear();
		}
		// "During the End Stage of each player's turn, if that player did not Fusion Cast a card this turn, they take 200
		// True Damage" (Screeching Cries from the Other Dimension, game v0.8.210): the condition reads on from the trigger.
		var readsOn = false;
		if ( effect.When.Count == 1 && effect.When[0].Op == "OP_WhenTurnEnds" && ifs.FirstOrDefault( op => op.Op == ChaosSpells.Rules.Blocks.IfPlayerFusionCastBlock.OpId ) is { } fused )
		{
			lead += ", " + OracleText.Of( fused );
			ifs.Remove( fused );
			readsOn = true;
			// "... this turn and controls no Fusion card, they take 200 True Damage" (Screeching Cries, game v0.8.408): a
			// second condition on that player joins the first with "and".
			foreach ( var more in ifs.Where( op => OracleText.Of( op ).StartsWith( "if that player ", StringComparison.Ordinal ) ).ToList() )
			{
				lead += " and " + OracleText.Of( more )["if that player ".Length..];
				ifs.Remove( more );
			}
		}
		// "When an enemy activates a card that Portrays or Assumes Fire": the Quick Cast's filter reads on from its trigger.
		var response = effect.When.Any( w => w.Op == "OP_QuickCastResponse" );
		foreach ( var op in ifs.Where( op => op.Op == "OP_IfTriggerIs" ).ToList() )
		{
			// The card names the Mastery the way players read it: "When an enemy activates a Fire card" (the Creation
			// Dragons), "an Ice or Fire card, or a "Selfish World" card"; a card's added Masteries count too.
			if ( response && TriggerKinds( op ) is { Length: > 0 } kinds && lead.EndsWith( " a card", StringComparison.Ordinal ) )
				lead = lead[..^" a card".Length] + " " + kinds;
			// "when an enemy activates a Damage type card's effect" (Lumeos the Offering, game v0.8.253).
			else if ( response && TriggerKinds( op ) is { Length: > 0 } effectKinds && lead.EndsWith( " a card effect", StringComparison.Ordinal ) )
				lead = lead[..^" a card effect".Length] + " " + effectKinds + "'s effect";
			else if ( response && OracleText.Of( op ) is { Length: > 0 } filter )
				lead += " " + filter;
			ifs.Remove( op );
		}
		// A Hand effect you activate that checks "if this card is in your hand" reads it as its precondition, the way
		// Abyss and Aura effects say where they work (Spawn cards, Niduus 2026-11-23): "While this card is in your hand,
		// you can pay 3 Light Mana and discard this card: ...".
		var fromHand = false;
		if ( activated && effect.Section == EffectSection.Hand
			&& ifs.FirstOrDefault( op => op.Op == "OP_IfCardIsIn" && IsThisCardInHand( op ) ) is { } inHand )
		{
			ifs.Remove( inHand );
			fromHand = true;
		}
		// "While this card is in your hand, you can reveal it and 1 Fusion card in your hand: ..." (Kitharas Fusion Motion).
		if ( activated && effect.Section == EffectSection.Hand && effect.Cost.Any( c => c.Op == "OP_CostRevealWithFusion" ) )
			fromHand = true;
		// "If your Mastery is Ice: When an enemy declares Combat against you, you can reveal this card and tribute 1 of your
		// Shields: Freeze that card for 1 round." (the Mastery Quick Casts, game v0.8.316): a Quick Cast's Mastery gate
		// leads, and it answers by being revealed. An every-N-turns wait prints in the limit line instead.
		// Without a Mastery gate it reads the same, minus the gate (Selfless World, game v0.8.342): "When an enemy
		// activates a card, you can reveal this card: Negate that activation, ...". Only when the wait is a family's
		// shared one that the limit line prints ("only once every 3 of your turns"), so other Quick Casts read as before.
		var gateless = ifs.All( op => op.Op != "OP_IfMastery" ) && ifs.Any( op => op.Op == "OP_TurnSpacing" ) && Spacing( card ).Length == 0
			&& card.Effects.Any( e => e.Section == EffectSection.ImportantTag && e.Text.Contains( "only once every", StringComparison.Ordinal ) );
		// "When an enemy Casts a Fusion or Darkness Enhanced card, you can reveal this card: ..." (Answer from Beneath, game
		// v0.8.402): a narrowed Cast answer reads the same way without a gate.
		var castsNarrowed = effect.When.Any( op => op.Op == "OP_QuickCastResponse" && op.Params.GetValueOrDefault( "Casts" ) is { Length: > 0 } );
		if ( response && card.IsQuickCast && effect.Section == EffectSection.Hand && EffectEngine.ResponseFrom( effect ) == "Hand"
			&& (ifs.FirstOrDefault( op => op.Op == "OP_IfMastery" ) is not null || gateless || castsNarrowed) )
		{
			var gate = ifs.FirstOrDefault( op => op.Op == "OP_IfMastery" );
			var others = ifs.Where( op => op != gate && op.Op != "OP_TurnSpacing" ).Select( OracleText.Of ).Where( t => t.Length > 0 ).ToList();
			var trigger = OracleText.Capitalize( string.Join( ", ", others.Prepend( lead ).Where( t => t.Length > 0 ) ) );
			var pay = costs.Count == 0 ? "" : " and " + string.Join( " and ", costs.Select( OracleText.Continue ).Select( c => c.Length > 0 ? char.ToLowerInvariant( c[0] ) + c[1..] : c ) );
			var does = Chain( effect.Then, first: true ).TrimStart( ',', ' ' );
			var stays = Sentences( effect.Always );
			var gateHead = gate is null ? "" : OracleText.Capitalize( OracleText.Of( gate ) ) + ": ";
			return Finish( $"{gateHead}{trigger}, you can reveal this card{pay}: {AfterColon( does )}" ) + (stays.Length > 0 ? " " + stays : "");
		}
		// The card's own every-N-rounds wait prints in its limit line ("..., and only once every 3 of your rounds"), not
		// as a lead (A Pact with The Lady of Death, a Cast card with "once every 3 of your rounds", game v0.8.324).
		// "If this card is Evade Cast from your Abyss, it gains 125 Combat ..." (The Loyal Phoenix, game v0.8.534): the
		// condition is the whole lead; its arrival is understood.
		if ( effect.When.Count == 1 && effect.When[0].Op == "OP_WhenArrives" && ifs.FirstOrDefault( op => op.Op == ChaosSpells.Rules.Blocks.IfRoseFromAbyssBlock.OpId ) is { } rose )
		{
			lead = OracleText.Of( rose );
			ifs.Remove( rose );
			readsOn = true;
		}
		if ( Spacing( card ).Length > 0 )
			ifs.RemoveAll( op => op.Op == "OP_TurnSpacing" );
		var conditions = ifs.Select( OracleText.Of ).Where( t => t.Length > 0 ).Select( Condition ).ToList();
		if ( fromHand )
			lead = lead.Length == 0 ? "While this card is in your hand" : $"While this card is in your hand, {LowerWhen( lead )}";

		// A Field effect of a card that stays out, set off by something other than this card itself, says where it
		// listens: "While this card is on the field, whenever a Damage Overtime on an enemy increases".
		if ( effect.Section is EffectSection.Field or EffectSection.Battlefield && when.Count > 0 && !activated && !response && !Passing( card )
			&& effect.When.All( w => !SelfTriggers.Contains( w.Op ) && !IsSelfFusionCast( w ) || w.Op == "OP_WhenTributed" && TriggerSubject( w ) != CardRef.This ) )
			lead = $"While this card is {OnWhat( effect )}, {LowerWhen( lead )}";
		// An Aura's trigger set off by something else says where it listens (Sanctum of the Thousand Eyed, game v0.8.179):
		// "While this card is your Aura, when a card is detached from ...".
		else if ( effect.Section == EffectSection.Field && when.Count > 0 && !activated && !response && IsAura( card )
			&& (lead.StartsWith( "when", StringComparison.OrdinalIgnoreCase ) || lead.StartsWith( "at the start of", StringComparison.OrdinalIgnoreCase ))
			&& effect.When.All( w => !SelfTriggers.Contains( w.Op ) && !IsSelfFusionCast( w ) ) )
			lead = $"While this card is your Aura, {LowerWhen( lead )}";
		// A Hand trigger set off by something else, paid by revealing this card, says where it works (Thousand Eyed
		// Duskwing, game v0.8.179): "While this card is in your hand, when ..., you can reveal this card: ...".
		var handTrigger = effect.Section == EffectSection.Hand && when.Count > 0 && !activated && !response && costs.Count > 0
			&& effect.Cost.Any( c => c.Op == "OP_CostRevealSelf" ) && effect.When.All( w => !SelfTriggers.Contains( w.Op ) );
		if ( handTrigger )
			lead = $"While this card is in your hand, {LowerWhen( lead )}";
		// A Battlefield effect you activate, or one that answers from the Battlefield, says where it works (Kitharas
		// Mordiael and Andromeda, game v0.8.52): "While this card is on the Battlefield, you can tribute it: ...".
		if ( effect.Section == EffectSection.Battlefield && (activated || response) )
			lead = lead.Length == 0 ? "While this card is on the Battlefield" : $"While this card is on the Battlefield, {LowerWhen( lead )}";
		// A Field effect that answers from the field says so too, attachments included (Taziiteth the Heavenly Dragon,
		// game v0.8.115): "While this card is on the field, when another player's Cast or activation targets you, ...".
		else if ( effect.Section == EffectSection.Field && response && !IsAura( card ) )
			lead = lead.Length == 0 ? "While this card is on the field" : $"While this card is on the field, {LowerWhen( lead )}";
		// An Aura's activated effects work from the Aura zone and say so (Kitharas Was Silenced, Niduus 2026-11-20). You only
		// ever have one Aura, so the card IS your Aura (Niduus 2026-11-27): "While this card is your Aura, you can Evade Cast ...".
		var fromAura = effect.Section == EffectSection.Field && activated && IsAura( card );
		if ( fromAura )
			lead = lead.Length == 0 ? "While this card is your Aura" : $"While this card is your Aura, {LowerWhen( lead )}";
		// An effect works only from the zone it names (wording audit, Niduus 2026-12-09): an activated Field effect with no
		// lead says so (Shaang: "While this card is on the field, you can detach 1: Move the Seal to another Reality.").
		else if ( effect.Section == EffectSection.Field && activated && lead.Length == 0 && !IsAura( card ) && (effect.Cost.Count > 0 || IsDomain( card )) && effect.If.Count == 0 )
			// A Domain that pays by sending itself from its zone (Phoenix Domain, Niduus 2027-01-01): "While this card is your
			// Domain". One whose token copies share its effects (Twisted Garden) keeps "on the field": every copy can use it.
			lead = IsDomain( card ) && effect.Cost.Any( c => c.Op is "OP_TributeSelf" or "OP_CostDomainSelf" )
				&& !card.Effects.Any( e => e.Always.Any( o => o.Op == "OP_SharedDomain" ) ) ? "While this card is your Domain" : "While this card is on the field";
		// Effects that work from the Abyss or Void say so first, unless the trigger is this card arriving there.
		// "When an enemy Exorcises this card" happens as the card lands in your Abyss (game v0.8.164).
		// "When an enemy effect sends this card from your hand or Deck to the Abyss" (Temple of the Phoenix, game v0.8.526) too.
		if ( effect.Section is EffectSection.Abyss or EffectSection.Void && !effect.When.Any( w => w.Op is "OP_WhenSentTo" or "OP_WhenExorcised" or ChaosSpells.Rules.Blocks.WhenEnemySendsToAbyssBlock.OpId ) )
		{
			// "in your Abyss": only you can use your own card's Abyss effects ("in the Abyss" would read as anyone's, Niduus 2026-11-27).
			var where = $"While this card is in your {effect.Section}";
			lead = lead.Length == 0 ? where : $"{where}, {LowerWhen( lead )}";
		}
		// "While this card is in your Abyss and "Twisted Garden" is the Domain" (Twisted Bloom, Niduus 2026-12-22): a
		// "while" condition joins the zone lead with "and" instead of a second "while".
		// 'While this card and "The Loyal Phoenix" are in your Abyss' (Phoenix Strike, game v0.8.527): a condition that
		// already names this card's zone takes the lead's place.
		if ( conditions.Count > 0 && lead == $"While this card is in your {effect.Section}"
			&& conditions[0].StartsWith( "while this card and ", StringComparison.OrdinalIgnoreCase ) && conditions[0].EndsWith( $"in your {effect.Section}", StringComparison.Ordinal ) )
		{
			lead = OracleText.Capitalize( conditions[0] );
			conditions.RemoveAt( 0 );
		}
		if ( conditions.Count > 0 && lead.StartsWith( "While this card is ", StringComparison.Ordinal ) && !lead.Contains( ',' )
			&& conditions[0].StartsWith( "while ", StringComparison.OrdinalIgnoreCase ) )
		{
			lead = $"{lead} and {conditions[0][6..]}";
			conditions.RemoveAt( 0 );
		}
		if ( conditions.Count > 0 )
			lead = Join( lead, lead.Length == 0 ? OracleText.Capitalize( string.Join( ", ", conditions ) ) : LowerDuring( string.Join( ", ", conditions ) ) );

		// Costs are optional when you choose to activate, or to answer a trigger ("you can Void this card").
		var cost = string.Join( " and ", costs );
		// "detach 1 attachment from a card you control, then tribute this card" (Grandmaster of the Abyssal Seal, game v0.8.160).
		if ( costs.Count > 1 && costs[^1].StartsWith( "tribute this card", StringComparison.OrdinalIgnoreCase ) )
			cost = string.Join( " and ", costs.Take( costs.Count - 1 ) ) + ", then " + OracleText.Continue( costs[^1] );
		// 'Void this card and 2 other non-"Phoenix" Select cards from your Abyss' (Phoenix Domain, Niduus 2026-12-31): two
		// Voids share one verb.
		cost = cost.Replace( "Void this card and Void ", "Void this card and " );
		// A Cast card's own "Tribute ...:" is its cost as printed; an effect you choose to activate says "you can tribute".
		// "When this card arrives on the Battlefield, you can pay 1000 HP: Possess ..." (Stolen Silhouette, game v0.8.164).
		var arrives = effect.When.Count == 1 && effect.When[0].Op == "OP_WhenArrives";
		// "While this card is on the field, when ..., you can discard 2 ...: ..." (Phoenix Domain, Niduus 2026-12-31): a Domain's
		// trigger with a cost is optional too.
		var domainTrigger = effect.Section == EffectSection.Field && when.Count > 0 && !activated && !response && IsDomain( card );
		if ( cost.Length > 0 && (activated || response || arrives || handTrigger || domainTrigger || effect.Section is EffectSection.Abyss or EffectSection.Void) && (!cost.StartsWith( "Tribute", StringComparison.Ordinal ) || activated
			// 'when an enemy targets a "Yharon" card you control, you can tribute 1 of your Shields' (Wyntr, game v0.8.261).
			|| response && effect.Section is EffectSection.Battlefield or EffectSection.Field
			// "When an enemy targets you, ..., you can tribute 2 Select cards in your hand: ..." (Calling of the Phoenix, game v0.8.526).
			|| response && effect.Section == EffectSection.Hand && EffectEngine.AnswersTargeting( effect )) )
			cost = (lead.Length == 0 || lead.EndsWith( "[qc]", StringComparison.Ordinal ) ? "You can " : "you can ") + (cost.StartsWith( "Tribute", StringComparison.Ordinal ) ? "t" + cost[1..] : OracleText.Continue( cost ));

		var head = Join( lead, cost );
		// A Hand answer that opens with its trigger starts the sentence ("When an enemy targets you, ...", Calling of the Phoenix).
		if ( response && effect.Section == EffectSection.Hand && head.Length > 0 && char.IsLower( head[0] ) && EffectEngine.AnswersTargeting( effect ) )
			head = OracleText.Capitalize( head );
		if ( head.Length == 0 && activated && effect.Section == EffectSection.Hand && effect.Then.Count > 0 )
			head = "You can";
		var body = Chain( effect.Then, first: true ).TrimStart( ',', ' ' );
		var lasting = Sentences( effect.Always );
		// "you can reveal this card in your hand: ..." answers (Shaang's Intercept, Enter the Ruine State, game v0.8.160).
		if ( response && costs.Count == 0 && EffectEngine.ResponseFrom( effect ) == "Reveal" && head.Length > 0 && body.Length > 0 )
		{
			const string attach = "Attach this card to that card: ";
			var answer = body.StartsWith( attach, StringComparison.Ordinal )
				? $"{head}, you can reveal this card and attach it to that card: {AfterColon( body[attach.Length..] )}"
				: $"{head}, you can reveal this card in your hand: {AfterColon( body )}";
			return (EffectEngine.AnswersTeamTargets( effect ) ? "Intercept: " : "") + Finish( answer ) + (lasting.Length > 0 ? " " + lasting : "");
		}
		// "If this card is tributed, Evade Cast this card": an "If ..." trigger with nothing to pay reads on with a comma,
		// as the game's cards print it (Kitharas Mordiael).
		var comma = !activated && costs.Count == 0 && conditions.Count == 0 && when.Count == 1 && lead.StartsWith( "If ", StringComparison.Ordinal )
			// "When this card arrives on the Battlefield, you can attach ..." (Kitharas Consumer): an optional step reads on with a comma.
			|| !activated && !response && costs.Count == 0 && conditions.Count == 0 && when.Count == 1 && lead.StartsWith( "When this card", StringComparison.Ordinal )
				&& body.StartsWith( "you can ", StringComparison.OrdinalIgnoreCase )
			// "When this card is Fusion Cast, Seal 1 Reality." (Shaang, game v0.8.160).
			|| !activated && !response && costs.Count == 0 && conditions.Count == 0 && effect.When.Count == 1 && IsSelfFusionCast( effect.When[0] );
		comma |= readsOn;
		// An optional effect with nothing to pay says "you can" before what it does ("While this card is your Aura, you can ...").
		// A Domain's free activated effect reads the same way (Screeching Cries' search, game v0.8.408): "While this card is
		// on the field, you can Select and Draw 1 Fusion card from your Side Deck; ...".
		if ( (fromAura || activated && effect.Section == EffectSection.Field && IsDomain( card ) && lead == "While this card is on the field")
			&& costs.Count == 0 && conditions.Count == 0 && head.Length > 0 && body.Length > 0 && !body.StartsWith( "you can ", StringComparison.OrdinalIgnoreCase ) )
			return Finish( $"{head}, you can {OracleText.Continue( body )}" ) + (lasting.Length > 0 ? " " + lasting : "");
		// A Battlefield effect you activate with nothing to pay is a permission (Malundus All-Seeing Thousand Eyed Dragon,
		// game v0.8.179): "While this card is on the Battlefield, you can attach up to X ...".
		if ( activated && effect.Section == EffectSection.Battlefield && costs.Count == 0 && conditions.Count == 0 && head.Length > 0 && body.Length > 0
			&& !body.StartsWith( "you can ", StringComparison.OrdinalIgnoreCase ) )
			return Finish( $"{head}, you can {OracleText.Continue( body )}" ) + (lasting.Length > 0 ? " " + lasting : "");
		// An effect you activate on the Battlefield or from the Abyss with only a condition and nothing to pay is a permission
		// once that condition holds (Nyxara the Maledictus, game v0.8.403): "While this card is on the Battlefield, if you
		// control another non-Fusion "Yharim" or "Yharon" card, you can Select and Draw ...".
		if ( activated && effect.Section is EffectSection.Battlefield or EffectSection.Abyss or EffectSection.Void && costs.Count == 0 && conditions.Count > 0
			&& head.Length > 0 && body.Length > 0 && !body.StartsWith( "you can ", StringComparison.OrdinalIgnoreCase ) && !body.Contains( ':' ) )
			return Finish( $"{head}, you can {OracleText.Continue( body )}" ) + (lasting.Length > 0 ? " " + lasting : "");
		// A trigger with nothing to pay whose step is optional reads on with a comma (Thousand Eyed Iris, Sanctum of the
		// Thousand Eyed, game v0.8.179): "..., when a "Thousand Eyed" Fusion card is Fusion Cast on your field, you can ...".
		comma |= !activated && !response && costs.Count == 0 && when.Count > 0 && body.StartsWith( "you can ", StringComparison.OrdinalIgnoreCase );
		// Wording audit (Niduus 2026-12-09): a trigger about this card ends in a colon, and "You can" after it makes it
		// optional: "When this card arrives on the Battlefield: You can ...", "When this card is Fusion Cast: Seal 1 Reality ...".
		if ( !activated && !response && costs.Count == 0 && lead.StartsWith( "When this card", StringComparison.Ordinal ) && !body.Contains( ':' ) )
			comma = false;
		// Niduus 2026-11-30: "When this card is sent to the Abyss: You can ..." keeps its colon; the "You can" after it is
		// what makes the trigger optional (Endymion, Defender of the Skies, game v0.8.258).
		if ( effect.When.Count == 1 && effect.When[0].Op == "OP_WhenSentTo" && body.StartsWith( "you can ", StringComparison.OrdinalIgnoreCase ) )
			comma = false;
		// "each time an enemy Casts a card, give them one 100 Fire Damage Overtime (3 rounds)" (Tyirius, the Banished
		// Tyrant, game v0.8.281): the enemy who Cast is "them", and the step reads on with a comma.
		if ( effect.When.Any( w => w.Op == ChaosSpells.Rules.Blocks.WhenEnemyCastsBlock.OpId ) )
		{
			body = Regex.Replace( body, @"^[Gg]ive (.+?) to target enemy\b", "give them $1" );
			comma = true;
		}
		// "at the start of each of your Rounds, tribute 1 other Select card you control or take 500 Fire damage": a joined
		// Choose one after a trigger reads on with a comma.
		if ( when.Count > 0 && effect.Then.Count == 1 && effect.Then[0].Op == "OP_Choice" && ChaosSpells.Rules.Blocks.ChoiceBlock.Joined( effect.Then[0] ) && body.Length > 0 )
		{
			body = char.ToLowerInvariant( body[0] ) + body[1..];
			comma = true;
		}
		// A response from the Abyss with nothing to pay is optional too (Yharon the Hatchling, Niduus 2026-11-28): "While this
		// card is in your Abyss, when an enemy takes True Damage, you can return this card to your hand."
		if ( response && effect.Section is EffectSection.Abyss or EffectSection.Void && costs.Count == 0 && conditions.Count == 0 && head.Length > 0 && body.Length > 0 )
			return Finish( $"{head}, you can {OracleText.Continue( body )}" ) + (lasting.Length > 0 ? " " + lasting : "");
		// A Hand effect with nothing to pay that doesn't use this card itself is activated by revealing it (Kitharas
		// Mordiael, Umbra, the Ruler of Rulers): "You can reveal this card in your hand: Select and Draw 1 ...".
		// A "Choose one" counts only its own lead-in: its options may use this card (Umbra's Fusion Cast option).
		var lead_in = body.StartsWith( "Choose one", StringComparison.OrdinalIgnoreCase ) ? "" : body.Replace( "attach this card to it as material", "" );
		if ( head == "You can" && !lead_in.Contains( "this card", StringComparison.OrdinalIgnoreCase ) )
			return Finish( $"You can reveal this card in your hand: {AfterColon( body )}" ) + (lasting.Length > 0 ? " " + lasting : "");
		// A Hand effect that casts this card itself once its condition holds reads as a permission (Sin, Kitharas
		// Umbella, game v0.8.140): "While you have exactly 4 Light Mana, ..., you can Evade Cast this card from your hand."
		if ( activated && effect.Section == EffectSection.Hand && costs.Count == 0 && conditions.Count > 0 && lasting.Length == 0
			&& Regex.IsMatch( body, "^(Evade|Elude) Cast this card$" ) )
			return Finish( $"{head}, you can {body}{(head.Contains( "in your hand", StringComparison.Ordinal ) ? "" : " from your hand")}" );
		// A Cast card's printed tribute followed by a check on the tributed card reads as two sentences (Kitharas Tribute,
		// game v0.8.159): "Tribute 1 Select card in your hand. If it has a listed cost of 7 Light Mana ..., Evade Cast ...".
		if ( !activated && head == cost && cost.StartsWith( "Tribute", StringComparison.Ordinal ) && body.StartsWith( "If ", StringComparison.Ordinal ) )
			return Finish( $"{head}; {Lower( body )}" ) + (lasting.Length > 0 ? " " + lasting : "");
		var text = head == "You can" ? $"You can {OracleText.Continue( body )}"
			: head.Length > 0 && body.Length > 0 ? $"{head}{(comma ? ", " + OracleText.Continue( body ) : ": " + AfterColon( body ))}" : head + body;
		if ( text.Length > 0 && lasting.Length > 0 )
			return Finish( text ) + " " + lasting;
		return text.Length > 0 ? Finish( text ) : lasting;
	}

	/// <summary>
	/// Bonuses joined with "and"; when every one counts in the same place, the place is said once at the end: "+100 per
	/// "Knight" card and +800 per differently named non-Fusion "Yharim" or "Yharon" card on your field and in your Abyss"
	/// (Nyxara the Maledictus, game v0.8.403).
	/// </summary>
	static string JoinBonuses( List<string> bonuses )
	{
		const string place = " on your field and in your Abyss";
		if ( bonuses.Count > 1 && bonuses.All( b => b.EndsWith( place, StringComparison.Ordinal ) ) )
			return string.Join( " and ", bonuses.Select( b => b[..^place.Length] ) ) + place;
		return string.Join( " and ", bonuses );
	}

	/// <summary>The colours of the Oath line (Niduus, 2026-11-30: navy, petrol and plum, so the three read apart).</summary>
	public const string OathColor = "#1c2f6e", RewardColor = "#0f5a78", BreakColor = "#7a1f5c";

	/// <summary>The same three, lighter, for the dark Fusion box (Niduus approved 2026-12-01).</summary>
	public const string FusionOathColor = "#9fb4ff", FusionRewardColor = "#7fd6ea", FusionBreakColor = "#f2a6d8";

	/// <summary>Whether the card is drawn on the dark Fusion box.</summary>
	public static bool OnFusionBox( CardDefinition card ) =>
		card is not null && ((card.Background ?? "").Contains( "fusionbackground", StringComparison.OrdinalIgnoreCase ) || !string.IsNullOrEmpty( card.FusionIcon ));

	/// <summary>"Oath: ...\nReward: ...\nBreak: ...", each word bold in its colour; the Reward and Break are the Oath block's texts.</summary>
	public static string OathLine( OperationBlock oath, CardDefinition card = null )
	{
		var dark = OnFusionBox( card );
		var block = BlockRegistry.Get<ChaosSpells.Rules.Blocks.OathBlock>();
		static string Part( string word, string color, string text ) => $"<b><color={color}>{word}:</color></b> {text.Trim()}";
		var reward = block.Value( oath, "Reward" ).Trim();
		var broken = block.Value( oath, "Break" ).Trim();
		return string.Join( "\n", new[]
		{
			Part( "Oath", dark ? FusionOathColor : OathColor, block.TaskText( oath ) ),
			Part( "Reward", dark ? FusionRewardColor : RewardColor, reward.Length > 0 ? Finish( reward ) : "nothing." ),
			Part( "Break", dark ? FusionBreakColor : BreakColor, broken.Length > 0 ? Finish( broken ) : "nothing." ),
		} );
	}

	/// <summary>
	/// "While this card Haunts an enemy, ..." (game v0.8.164): a rule ("they can not Select and Draw") or a trigger on the
	/// haunted enemy ("whenever they Cast a card, they take 100 Spectre damage").
	/// </summary>
	static string Haunting( CardDefinition card, CardEffect effect )
	{
		const string lead = "While this card Haunts an enemy, ";
		var rules = effect.Always.Select( OracleText.Of ).Where( t => t.Length > 0 ).Select( t => t.StartsWith( lead, StringComparison.Ordinal ) ? t[lead.Length..] : t ).ToList();
		var when = effect.When.Select( w => OracleText.Of( w ).TrimEnd( ':' ) ).Where( t => t.Length > 0 ).ToList();
		var body = Chain( effect.Then, first: true ).TrimStart( ',', ' ' );
		// "target enemy" in a Haunt effect is the haunted enemy, so it reads "they" and "them" (Noxius, game v0.8.259:
		// "they mill 1, and if it is a Damage type card, they take 300 Shadow damage").
		body = Regex.Replace( body, @"(^|, |then |and )[Tt]arget enemy (\w+?)s\b", m => m.Groups[1].Value + "they " + m.Groups[2].Value );
		body = Regex.Replace( body, @"\bto target enemy\b", "to them" );
		// "..., they take 100 Spectre damage": the haunted enemy reads on in lower case.
		if ( body.StartsWith( "They ", StringComparison.Ordinal ) )
			body = "t" + body[1..];
		var parts = new List<string>();
		if ( when.Count > 0 && body.Length > 0 )
			parts.Add( $"{LowerWhen( string.Join( " or ", when ) )}, {OracleText.Continue( body )}" );
		else if ( body.Length > 0 )
			parts.Add( OracleText.Continue( body ) );
		parts.AddRange( rules );
		return parts.Count == 0 ? "" : Finish( lead + string.Join( ", and ", parts ) );
	}

	/// <summary>"if this card is in your hand" and nowhere else: the precondition of a Hand effect.</summary>
	static bool IsThisCardInHand( OperationBlock op )
	{
		var block = BlockRegistry.Get( op.Op );
		return string.Equals( block.Value( op, "Card" ), CardRef.This, StringComparison.OrdinalIgnoreCase )
			&& Places.Parse( block.Value( op, "Places" ) ) is [Places.Hand];
	}

	/// <summary>Triggers about this card itself ("When this card arrives on the Battlefield"): they need no "While ..." lead.</summary>
	static readonly HashSet<string> SelfTriggers = new( StringComparer.Ordinal )
	{
		"OP_WhenArrives", "OP_WhenLeavesField", "OP_WhenCast", "OP_WhenSentTo", "OP_WhenDiscarded", "OP_WhenTributed", "OP_Activate", "OP_QuickCastResponse",
		// "When this card Thaws" (game v0.8.164).
		"OP_WhenThaws",
	};

	/// <summary>"When this card is Fusion Cast" (Kitharas Devourer): a trigger about this card itself.</summary>
	static bool IsSelfFusionCast( OperationBlock op ) =>
		op.Op == "OP_WhenFusionCast" && BlockRegistry.Get( op.Op )?.Value( op, "Card" ) == "this card";

	static string OnWhat( CardEffect effect ) => effect.Section == EffectSection.Battlefield ? "on the Battlefield" : "on the field";

	static bool IsDomain( CardDefinition card ) => card?.Types.Any( t => t == "Domain" ) == true;

	static bool IsAura( CardDefinition card ) => card?.Types.Any( t => t is "PositiveAura" or "NegativeAura" or "Aura" ) == true;

	/// <summary>Cast, Domain and Aura cards: their Field effects need no "While this card is on the field" (Cast cards leave, Domains and Auras only work there).</summary>
	static bool Passing( CardDefinition card ) =>
		card?.Types.Any( t => t is "Cast" or "Domain" or "PositiveAura" or "NegativeAura" or "Aura" or "QuickCast" ) == true;

	/// <summary>"a Fire card", "an Ice or Fire card", 'an Ice card, or a "Selfish World" card' from an OP_IfTriggerIs filter.</summary>
	static string TriggerKinds( OperationBlock op )
	{
		var block = BlockRegistry.Get( op.Op );
		var masteries = block.Value( op, "Mastery" ).Split( '/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
		var name = block.Value( op, "OrName" ).Trim();
		// "a Damage type card" (Lumeos the Offering, game v0.8.253): the card type reads after the Masteries.
		var type = block.Params.Any( p => p.Key == "Type" ) ? block.Value( op, "Type" ).Trim() : "";
		var typed = type.Length > 0 ? type + " type" : "";
		if ( masteries.Length == 0 && typed.Length == 0 )
			return name.Length > 0 ? $"a \"{name}\" card" : "";
		var list = masteries.Length == 0 ? "" : masteries.Length == 1 ? masteries[0] : string.Join( ", ", masteries[..^1] ) + " or " + masteries[^1];
		var kind = string.Join( " ", new[] { list, typed }.Where( w => w.Length > 0 ) );
		var article = "AEIOU".Contains( char.ToUpperInvariant( kind[0] ) ) ? "an" : "a";
		return $"{article} {kind} card" + (name.Length > 0 ? $", or a \"{name}\" card" : "");
	}

	/// <summary>"When ..." and "Whenever ..." read on in lower case after "While this card is in your Abyss, ".</summary>
	/// <summary>
	/// "During your Main Stage" read on after a lead (the Albetta tribute, game v0.8.380): "While this card is on the
	/// Battlefield, during your Main Stage, you can tribute this card: ...".
	/// </summary>
	static string LowerDuring( string text ) => text.StartsWith( "During ", StringComparison.Ordinal ) ? "d" + text[1..] : text;

	static string LowerWhen( string lead ) =>
		Regex.IsMatch( lead, "^(When|Whenever|If|During|At) " ) ? char.ToLowerInvariant( lead[0] ) + lead[1..] : lead;

	/// <summary>What follows a colon starts with a capital, always (Niduus 2026-12-03): "...: Deal 400 Death damage", "...: You draw 2 cards".</summary>
	public static string AfterColon( string text ) => OracleText.Capitalize( text );

	/// <summary>The card a WHEN block is about, as a card blank names it ("this card"), or empty when it names another.</summary>
	static string TriggerSubject( OperationBlock when )
	{
		var block = BlockRegistry.Get( when.Op );
		var card = block?.Params.Any( p => p.Key == "Card" ) == true ? block.Value( when, "Card" ) : "";
		// Triggers with no card blank are about this card ("When this card is sent to the Abyss").
		return card.Length == 0 || card == CardRef.This ? CardRef.This : "";
	}

	/// <summary>A condition reads as an "if" clause unless it already sets its own timing ("While...", "During...", "If Enhanced:").</summary>
	static string Condition( string text )
	{
		text = text.TrimEnd( ':' );
		var first = text.Split( ' ', 2 )[0];
		// "[qc]" (during either player's turn, except during Combat) reads on its own (Spawn of the Thousand Eyed, game v0.8.179).
		return first is "if" or "If" or "While" or "while" or "During" or "during" or "only" or "Only" or "[qc]" ? text : "if " + OracleText.Continue( text );
	}

	/// <summary>THEN blocks as one sentence: the first as written (or after ", Then"), the rest after Also and Finally.</summary>
	static string Chain( IEnumerable<OperationBlock> blocks, bool first = false )
	{
		var list = blocks.ToList();
		// "Reveal the top card of your Main Deck: if it is not a Damage type card, Void it and give one 220 Fire Damage
		// Overtime (3 rounds) to target enemy, then repeat this until a Damage type card is revealed, and send that card to
		// the Abyss" (Infernity in Emptiness, game v0.8.215): the blocks after the loop are what each miss does.
		var loop = list.FindIndex( o => o.Op == "OP_RevealTopUntil" );
		if ( loop >= 0 && BlockRegistry.Get( list[loop].Op ) is { } reveal )
		{
			var each = list.Skip( loop + 1 ).Select( OracleText.Of ).Where( t => t.Length > 0 ).Select( OracleText.Continue ).ToList();
			var sentence = reveal.Text( list[loop] ) + (each.Count > 0 ? " and " + string.Join( " and ", each ) : "") + ", " + ChaosSpells.Rules.Blocks.RevealTopUntilBlock.Tail( list[loop] );
			var head = Chain( list.Take( loop ).Select( OracleText.Of ), first );
			if ( head.Length == 0 )
				return first ? OracleText.Capitalize( sentence ) : ", then " + OracleText.Continue( sentence );
			return head + ", then " + OracleText.Continue( sentence );
		}
		// "they mill 1, and if it is a Damage type card, they take 300 Shadow damage" (Noxius, game v0.8.259): a typed
		// mill and the damage counted from it read as one part.
		var texts = new List<string>();
		for ( var i = 0; i < list.Count; i++ )
		{
			var pair = i + 1 < list.Count ? OracleText.MillThenDamage( list[i], list[i + 1] ) : "";
			if ( pair.Length > 0 ) { texts.Add( pair ); i++; continue; }
			// "Give 1 Mend and one Menace Mantle to target enemy: Destroy the next card they Cast, ..." (Menace, game
			// v0.8.387): a Mend and a Cast Mantle for the same player read as one gift.
			if ( i + 1 < list.Count && list[i].Op == "OP_GainMend" && list[i + 1].Op == "OP_RegisterMasteryCastNegate"
				&& BlockRegistry.Get( list[i].Op ) is { } gift && BlockRegistry.Get( list[i + 1].Op ) is { } castMantle
				&& gift.Value( list[i], "Who" ) == castMantle.Value( list[i + 1], "Who" ) )
			{
				var count = Math.Max( 1, gift.Number( list[i], "Count" ) );
				var mantleText = castMantle.Text( list[i + 1] );
				texts.Add( $"Give {count} {(count == 1 ? "Mend" : "Mends")} and " + (mantleText.StartsWith( "Give ", StringComparison.Ordinal ) ? mantleText[5..] : mantleText) );
				i++;
				continue;
			}
			// "You gain 1 Mend and one 500 Shield" (Ward of Old Songs, game v0.8.316): a Mend and a boon for the same player.
			if ( i + 1 < list.Count && list[i].Op == "OP_GainMend" && BlockRegistry.Get( list[i].Op ) is { } mend
				&& mend.Value( list[i], "Who" ) is var mendWho && OracleText.ItemWho( list[i + 1] ) == mendWho && OracleText.Item( list[i + 1] ) is { Length: > 0 } boon )
			{
				var count = Math.Max( 1, mend.Number( list[i], "Count" ) );
				texts.Add( $"{(mendWho == Who.You ? "you" : mendWho)} gain {count} Mend and {boon}" );
				i++;
				continue;
			}
			texts.Add( OracleText.Of( list[i] ) );
		}
		return Chain( texts, first );
	}

	static string Chain( IEnumerable<string> texts, bool first )
	{
		var parts = JoinDraws( texts.Where( t => t.Length > 0 ).ToList() );
		// "For the rest of this turn, you can only Cast or activate Crimson cards" after what the effect does opens its
		// own sentence (Kitharas Mordiael and Umbella, game v0.8.140): "... from your Main Deck. For the rest of this turn, ...".
		// Not the lock that reads on from a negate ("Negate that activation, then for the rest of this turn, you can only
		// Cast or activate cards of that card's Mastery", Lumeos the Offering, game v0.8.253): it is the same effect, so
		// it stays in the one sentence (a period ends an effect, Niduus 2026-11-22).
		var rest = parts.Count < 2 ? -1 : parts.FindIndex( 1, p => p.StartsWith( "for the rest of this turn, you can only", StringComparison.OrdinalIgnoreCase )
			&& !p.Contains( "cards of that card's Mastery", StringComparison.Ordinal ) );
		// Wording audit (Niduus 2026-12-09): one effect, one sentence, so it reads on: "..., then for the rest of this turn, ...".
		if ( rest > 0 )
			return Chain( parts.Take( rest ), first ).TrimEnd( '.' ) + ", then " + OracleText.Continue( Chain( parts.Skip( rest ), true ).TrimStart( ',', ' ' ) );
		// A gate such as "If your mastery is Fire:" ends the sentence; what follows is a new one under that gate.
		var gate = parts.FindIndex( p => p.EndsWith( ':' ) );
		if ( gate >= 0 )
		{
			var before = Chain( parts.Take( gate ), first );
			var after = Chain( parts.Skip( gate + 1 ), true ).TrimStart( ',', ' ' );
			var sentence = $"{OracleText.Capitalize( parts[gate] )} {AfterColon( after )}".Trim();
			if ( before.Length == 0 && first )
				return sentence;
			// Wording audit (Niduus 2026-12-09): a gate after what the effect did stays in the one sentence:
			// "...from your Deck; if your Mastery is Ice, you gain three 300 Shields.".
			var clause = $"{Lower( parts[gate].TrimEnd( ':' ) )}, {OracleText.Continue( after )}".Trim();
			return before.Length == 0 ? "; " + clause : before.TrimEnd( '.' ) + "; " + clause;
		}
		// A block that opens its own sentence ("Then, if you do not control another "Kitharas" card, Void this card")
		// ends the one before it rather than stacking a second "Then".
		// "If you do, for the next 6 Rounds ..." (the Creation Dragons, game v0.8.161) opens its own sentence too.
		// "Then you heal 125 per ..." (The Love of Two Knights) and "If a "Creation Dragon" card is on the field, ..."
		// (Shurigana, the First Hatchling, game v0.8.160) as well.
		var own = parts.Count < 2 ? -1 : parts.FindIndex( 1, p => p.StartsWith( "Then, " ) || p.StartsWith( "If you do, " ) || p.StartsWith( "Then you " ) || p.StartsWith( "If ", StringComparison.Ordinal ) );
		// Wording audit (Niduus 2026-12-09): they read on in the same sentence: "..., then if ...", "...; if you do, ...".
		if ( own > 0 )
		{
			var head = Chain( parts.Take( own ), first ).TrimEnd( '.' );
			var tail = Chain( parts.Skip( own ), true ).TrimStart( ',', ' ' );
			if ( tail.StartsWith( "Then, ", StringComparison.Ordinal ) )
				return head + ", then " + tail["Then, ".Length..];
			if ( tail.StartsWith( "Then ", StringComparison.Ordinal ) )
				return head + ", then " + tail["Then ".Length..];
			return head + "; " + Lower( tail );
		}
		var text = "";
		var joined = 0;
		for ( var i = 0; i < parts.Count; i++ )
		{
			// "Select and Draw 1 card from your Deck and reveal it" (In Desperate Need, game v0.8.108): a part that
			// finishes the one before it joins it with no connector of its own and uses none up.
			if ( i > 0 && parts[i].StartsWith( "and reveal", StringComparison.Ordinal ) )
			{
				text += " " + parts[i];
				joined++;
				continue;
			}
			if ( first && i == 0 )
			{
				text = OracleText.Capitalize( parts[0] );
				continue;
			}
			// "..., then they gain Anchored 6 Rounds, and each time one of them is destroyed or tributed while it has that
			// Anchored, Heal 1400" (The Love of Two Knights, game v0.8.251): the heal finishes the Anchored part.
			if ( i > 0 && (parts[i].StartsWith( "and each time one of them is destroyed", StringComparison.Ordinal )
				|| parts[i].StartsWith( "and if it is destroyed or tributed", StringComparison.Ordinal )) )
			{
				text += ", " + parts[i];
				joined++;
				continue;
			}
			// "Negate that activation, and if you do, put that card on the bottom of its owner's Deck, Void this card, and you
			// gain Light Mana equal to half of that card's listed Light Mana cost" (Selfless World, game v0.8.342): what an
			// "and if you do" negate gets reads on as one list, not after a "then".
			if ( i > 0 && parts[i].StartsWith( "you gain Light Mana equal to", StringComparison.Ordinal ) && parts[i].Contains( "that card's listed", StringComparison.Ordinal )
				&& text.Contains( "and if you do", StringComparison.Ordinal ) )
			{
				const string self = ", and Void this card";
				text = text.EndsWith( self, StringComparison.Ordinal ) ? text[..^self.Length] + ", Void this card, and " + parts[i] : text + ", and " + parts[i];
				joined++;
				continue;
			}
			// "and if you do, target enemy sends ..." (Carnage) brings its own connector.
			if ( parts[i].StartsWith( "and if you do", StringComparison.Ordinal ) )
			{
				text += ", " + parts[i];
				continue;
			}
			// "Select and Draw 1 Fusion card from your Side Deck; you can not Cast it this turn, and cards you control with
			// its name have their effects negated for the rest of this turn" (Screeching Cries, game v0.8.210): the
			// limits on the drawn card follow a semicolon and join each other with "and".
			if ( parts[i].StartsWith( "you can not Cast it", StringComparison.Ordinal ) )
			{
				text += "; " + parts[i];
				joined++;
				continue;
			}
			if ( i > 0 && parts[i - 1].StartsWith( "you can not Cast it", StringComparison.Ordinal ) && parts[i].StartsWith( "cards you control with its name", StringComparison.Ordinal ) )
			{
				text += ", and " + parts[i];
				joined++;
				continue;
			}
			// "Evade Cast 1 Select "Twin" "Knight" card from your hand or Side Deck, and it gains Final Will, then Void this card
			// or 1 Select "Yhar" card from your Abyss" (Nyxara the Maledictus, game v0.8.403): what the cast card gains
			// finishes the cast when the price follows, so the price still gets "then".
			if ( i > 0 && i < parts.Count - 1 && parts[i].StartsWith( "it gains ", StringComparison.Ordinal ) && parts[i - 1].Contains( " Cast ", StringComparison.Ordinal )
				&& parts[i + 1].StartsWith( "Void this card or ", StringComparison.Ordinal ) )
			{
				text += ", and " + parts[i];
				joined++;
				continue;
			}
			// A gate that reads on ("Then, if 1 or more of them are Duo-Mastery,") takes the next part without a connector.
			if ( text.EndsWith( ',' ) )
			{
				// "...; if it is a "Twin" card, Evade Cast it, then if another ..." (Twin Conflictions, game v0.8.423): the part
				// a gate reads on into uses no connector up, so the next one still says "then".
				text += " " + OracleText.Continue( parts[i] );
				joined++;
				continue;
			}
			var n = (first ? i - 1 : i) - joined;
			// Then, Also, Finally; anything past three joins the last one with "and" rather than stacking connectors.
			text += n < Connectors.Length - 1 || (n == Connectors.Length - 1 && i == parts.Count - 1)
				? $", {Connectors[Math.Min( n, Connectors.Length - 1 )]} {OracleText.Continue( parts[i] )}"
				: $", and {OracleText.Continue( parts[i] )}";
		}
		return text;
	}

	/// <summary>
	/// Two Select and Draws from the same place read as one: "Select and Draw 1 card with a listed cost of 7 Light Mana
	/// and 1 "Kitharas" card from your Main Deck" (Kitharas Umbella, game v0.8.140).
	/// </summary>
	static List<string> JoinDraws( List<string> parts )
	{
		var joined = new List<string>();
		foreach ( var part in parts )
		{
			var prev = joined.Count > 0 ? joined[^1] : null;
			var from = part.LastIndexOf( " from your ", StringComparison.Ordinal );
			var prevFrom = prev?.LastIndexOf( " from your ", StringComparison.Ordinal ) ?? -1;
			if ( from > 0 && prevFrom > 0 && part.StartsWith( "Select and Draw ", StringComparison.Ordinal ) && prev.StartsWith( "Select and Draw ", StringComparison.Ordinal )
				&& part[from..] == prev[prevFrom..] && !prev["Select and Draw ".Length..prevFrom].Contains( " and " ) )
				joined[^1] = prev[..prevFrom] + " and " + part["Select and Draw ".Length..];
			else
				joined.Add( part );
		}
		return joined;
	}

	/// <summary>Keywords as one list: "Lifesteal: 50%, Final Will."</summary>
	static string KeywordList( IEnumerable<OperationBlock> blocks ) =>
		Finish( string.Join( ", ", blocks.Select( OracleText.Of ).Where( t => t.Length > 0 ) ) );

	/// <summary>Lasting (ALWAYS) blocks, one sentence each.</summary>
	static string Sentences( IEnumerable<OperationBlock> blocks ) =>
		Statements( blocks.Select( OracleText.Of ).Where( t => t.Length > 0 ).ToList() );

	/// <summary>Lower-cases the first letter ("If you do" -> "if you do").</summary>
	static string Lower( string text ) => string.IsNullOrEmpty( text ) ? text : char.ToLowerInvariant( text[0] ) + text[1..];

	static string Join( string a, string b ) => a.Length == 0 ? b : b.Length == 0 ? a : $"{a}, {b}";

	/// <summary>Ends the sentence with one full stop (a sentence ending in ":" or ")" keeps a stop too).</summary>
	static string Finish( string text )
	{
		text = text.Trim().TrimEnd( ',', ';' );
		if ( text.Length == 0 ) return text;
		if ( text.EndsWith( ':' ) ) text = text.TrimEnd( ':' );
		return text.EndsWith( '.' ) || text.EndsWith( '!' ) ? text : text + ".";
	}

	/// <summary>The effect whose "Choose one" prints <paramref name="option"/>, or null.</summary>
	static CardEffect ChoiceHolder( CardDefinition card, CardEffect option ) =>
		card.Effects.FirstOrDefault( e => e.Section != EffectSection.Option && e.Then.Any( o => o.Op == "OP_Choice"
			&& ChaosSpells.Rules.Blocks.ChoiceBlock.Options( o ).Any( t => t.Trim() == (option.Text ?? "").Trim() ) ) );

	/// <summary>
	/// The end note for once-per limits, as Niduus's cards print them (2026-11-21): "You can only activate this card's
	/// Aura and Abyss effects once per turn.", "You can only activate this card's Field effect once per turn and its
	/// Abyss effect once per Conflict." Effects with the same limit share one list. An Aura's (or Domain's) Field effect
	/// is named after its zone, and a Cast or Quick Cast card's own effect is the card itself ("You can only activate
	/// this card once per turn and its Abyss effect once per Conflict."). Empty when no effect has a limit, or the card
	/// already has its own Important Tag line.
	/// </summary>
	public static string UsageLine( CardDefinition card )
	{
		// A rule line made of blocks ("If this card's activation is negated, return it to your hand instead", the Phoenix
		// Quick Casts, game v0.8.526) is not a hand-typed limit line: the card still gets its once-per note.
		if ( card.Effects.Any( e => e.Section == EffectSection.ImportantTag && !IsInnate( e ) && !IsFamilyLimit( e ) && e.Always.Count == 0 ) )
			return "";
		// Every limited effect shares one "once per turn" count (Phoenix Domain, Niduus 2027-01-01: "You can only activate
		// each effects once per turn and once that turn"): "You can only activate 1 of this card's effects per turn."
		var sharing = card.Effects.Where( e => e.Cost.Any( o => o.Op == ChaosSpells.Rules.Blocks.TimesPerTurnBlock.OpId ) ).ToList();
		if ( sharing.Count >= 2 && SharedName( sharing[0] ) is { } one && sharing.All( e => SharedName( e ) == one && Times( e ) == "once per turn" )
			&& card.Effects.Where( e => e.Usage is EffectUsage.OncePerTurn or EffectUsage.OncePerRound or EffectUsage.OncePerConflict || Times( e ) is not null ).All( sharing.Contains ) )
			return "You can only activate 1 of this card's effects per turn.";
		// Effects whose text already prints their limit ("Once per turn, ..." typed by hand) need no note for it.
		var groups = card.Effects
			.Where( e => !(e.Section == EffectSection.ImportantTag && IsFamilyLimit( e )) )
			.Where( e => e.Usage is EffectUsage.OncePerTurn or EffectUsage.OncePerRound or EffectUsage.OncePerConflict || Times( e ) is not null )
			.Where( e => !(string.IsNullOrWhiteSpace( e.Text ) ? (e.HasOperations ? Write( card, e ) : "") : e.Text).Contains( "once per", StringComparison.OrdinalIgnoreCase ) )
			.GroupBy( e => Times( e ) ?? e.Usage switch { EffectUsage.OncePerTurn => "once per turn", EffectUsage.OncePerRound => "once per round", _ => "once per Conflict" } )
			.Select( g => (Self: g.Any( e => IsSelf( card, e ) ), Effects: g.Where( e => !IsSelf( card, e ) ).ToList(), Per: g.Key) )
			.OrderByDescending( g => g.Self )
			.ToList();
		if ( groups.Count == 0 )
			return "";
		var parts = new List<string>();
		foreach ( var (self, all, per) in groups )
		{
			// "Choose one" options with their own limit (Umbra, the Ruler of Rulers, game v0.8.123) are named by the effect
			// that holds the choice: 'each of "Umbra, the Ruler of Rulers"'s Hand effect choices, and its Battlefield and
			// Abyss effects, once per Conflict'.
			// An option that shares a named count with other effects (Phoenix Domain's Void choice and Abyss Void effect,
			// Niduus 2026-12-31) prints under that name with them: "and its Void effects once per Conflict".
			var choices = all.Where( e => e.Section == EffectSection.Option && SharedName( e ) is null ).Select( e => ChoiceHolder( card, e ) ).Where( e => e is not null )
				.Select( e => SectionName( card, e ) ).Distinct().ToList();
			// An effect printed under its own ability name ("Intercept: When an enemy ...", Shaang) is named by it:
			// "You can only activate this card's Intercept once per Conflict and its Field effect once per turn."
			var abilities = all.Where( e => e.Section != EffectSection.Option ).Select( AbilityName ).Where( n => n is not null ).Distinct().ToList();
			var effects = all.Where( e => (e.Section != EffectSection.Option || SharedName( e ) is not null) && AbilityName( e ) is null ).ToList();
			var names = effects.Select( e => SharedName( e ) ?? SectionName( card, e ) ).Distinct().ToList();
			var noun = (effects.Any( e => SharedName( e ) is not null ) ? names.Count : effects.Count) == 1 ? "effect" : "effects";
			// A limit every copy shares (Usage scope "Same name") names the card: 'You can only activate "Carnage"'s Aura and
			// Abyss effects once per Conflict.' (Niduus 2026-11-27).
			var shared = all.Count > 0 && all.All( e => e.UsageScope == EffectUsageScope.SameName );
			var owner = parts.Count == 0 && !self ? (shared ? $"\"{card.Name}\"'s" : "this card's") : "its";
			if ( abilities.Count > 0 && choices.Count == 0 && !self )
			{
				var named = names.Count == 0 ? Series( abilities ) : $"{Series( abilities )} and {Series( names )} {noun}";
				parts.Add( $"{owner} {named} {per}" );
				continue;
			}
			if ( choices.Count > 0 && !self )
			{
				var each = $"each of {owner} {Series( choices )} effect choices";
				parts.Add( names.Count == 0 ? $"{each} {per}" : $"{each}, and its {Series( names )} {noun}, {per}" );
				continue;
			}
			// A Cast or Quick Cast card whose limit every copy shares: 'You can only activate 1 "Recreation of a Creation
			// Dragon" per Conflict.' (game v0.8.160).
			if ( self && names.Count == 0 && parts.Count == 0 && card.Effects.Where( e => IsSelf( card, e ) ).All( e => e.UsageScope == EffectUsageScope.SameName ) )
			{
				parts.Add( $"1 \"{card.Name}\" {per.Replace( "once ", "" )}" );
				continue;
			}
			var what = self
				? (names.Count == 0 ? "this card" : $"this card and its {Series( names )} {noun}")
				: $"{owner} {Series( names )} {noun}";
			// "You can only activate this card once per turn, and only once every 2 of your turns." (Blood Price, game v0.8.316).
			var wait = self ? Spacing( card ) : "";
			parts.Add( $"{what} {per}{wait}" );
		}
		return $"You can only activate {Series( parts )}.";
	}

	/// <summary>
	/// "twice per Conflict", "3 times per turn": an effect limited by an OP_TimesPerTurn cost (Twisted Bloom's Abyss effect,
	/// Niduus 2026-12-22), or null when it has none.
	/// </summary>
	static string Times( CardEffect effect )
	{
		var op = effect.Cost.FirstOrDefault( o => o.Op == ChaosSpells.Rules.Blocks.TimesPerTurnBlock.OpId );
		if ( op is null || BlockRegistry.Get( op.Op ) is not { } block )
			return null;
		var count = Math.Max( 1, block.Number( op, "Count" ) );
		var times = count switch { 1 => "once", 2 => "twice", _ => $"{count} times" };
		var per = block.Value( op, "Per" ) == "Conflict" ? "Conflict" : "turn";
		// "once per turn and twice per Conflict" (Last Rites of the Phoenix, Niduus 2026-12-31): a per-Conflict count on
		// top of the effect's own once-per limit.
		var own = effect.Usage switch { EffectUsage.OncePerTurn => "once per turn", EffectUsage.OncePerRound => "once per round", _ => null };
		if ( per == "Conflict" && own is not null )
			return $"{own} and {times} per Conflict";
		return $"{times} per {per}";
	}

	/// <summary>
	/// The word effects that share one OP_TimesPerTurn count print under ("its Void effect once per Conflict": Phoenix
	/// Domain's Void effect works from the Domain zone and from the Abyss, Niduus 2026-12-31), or null.
	/// </summary>
	static string SharedName( CardEffect effect )
	{
		var op = effect.Cost.FirstOrDefault( o => o.Op == ChaosSpells.Rules.Blocks.TimesPerTurnBlock.OpId );
		var shared = op?.Params.GetValueOrDefault( "Shared" )?.Trim() ?? "";
		return shared.Length == 0 ? null : char.ToUpperInvariant( shared[0] ) + shared[1..];
	}

	/// <summary>
	/// ", and only once every 2 of your turns": the card's own every-N-turns wait (OP_TurnSpacing on its own effect,
	/// counted for this card alone), or "" when it has none.
	/// </summary>
	static string Spacing( CardDefinition card )
	{
		var block = BlockRegistry.Get( "OP_TurnSpacing" );
		var op = card.Effects.Where( e => IsSelf( card, e ) ).SelectMany( e => e.If ).FirstOrDefault( o => o.Op == "OP_TurnSpacing" );
		if ( block is null || op is null || block.Number( op, "Turns" ) <= 0 )
			return "";
		var family = block.Value( op, "Family" ).Trim();
		if ( family.Length > 0 && family != card.Name )
			return "";
		var per = block.Value( op, "Per" ) == "Round" ? "rounds" : "turns";
		return $", and only once every {block.Number( op, "Turns" )} of your {per}";
	}

	/// <summary>The ability name an effect's text opens with ("Intercept: ..."), or null. Combat lines are not abilities.</summary>
	static string AbilityName( CardEffect effect )
	{
		var m = System.Text.RegularExpressions.Regex.Match( effect.Text ?? "", @"^([A-Z][A-Za-z]+):\s" );
		return m.Success && m.Groups[1].Value is not ("Combat" or "Agnostic" or "Bound" or "Exclusive") ? m.Groups[1].Value : null;
	}

	/// <summary>
	/// An Important Tag that is only a name-wide limit ('You can only activate 1 "Spawn" card per round.'): it is its own
	/// line, so the card's once-per end note still follows it (Spawn cards, Niduus 2026-11-23).
	/// </summary>
	public static bool IsFamilyLimit( CardEffect effect ) =>
		effect.Always.Count > 0 && effect.Always.All( op => op.Op == "OP_ActivationLimit" )
		&& effect.When.Count + effect.If.Count + effect.Cost.Count + effect.Then.Count == 0;

	/// <summary>
	/// Every "You can only activate ..." limit statement on a card printed as one sentence (Niduus, 2026-11-28):
	/// 'You can only activate 1 "Spawn" card per round, and this card's Hand effect once per Conflict.' A line that
	/// doesn't open with "You can only activate" stays its own sentence after the joined one.
	/// </summary>
	public static string JoinLimits( IReadOnlyList<string> lines )
	{
		const string lead = "You can only activate ";
		var parts = new List<string>();
		var other = new List<string>();
		foreach ( var line in lines.Select( l => l.Trim() ).Where( l => l.Length > 0 ) )
		{
			if ( line.StartsWith( lead, StringComparison.OrdinalIgnoreCase ) )
				parts.Add( line[lead.Length..].TrimEnd( '.', ' ' ) );
			else
				other.Add( line );
		}
		var joined = parts.Count == 0 ? "" : lead + string.Join( ", and ", parts ) + ".";
		return string.Join( " ", other.Prepend( joined ).Where( l => l.Length > 0 ) );
	}

	/// <summary>A Cast or Quick Cast card's own effect (its Field or Hand effect): activating it is activating the card.</summary>
	// A Cast card's Hand effect you activate on its own (Kitharas Fusion Motion: "you can reveal it and 1 Fusion card in
	// your hand") is not the card being cast, so it is named: "and its Hand effect once per turn". A Quick Cast card's
	// Hand effect is the card itself.
	static bool IsSelf( CardDefinition card, CardEffect effect ) =>
		card?.Types.Any( t => t is "Cast" or "QuickCast" ) == true
		&& (effect.Section == EffectSection.Field || effect.Section == EffectSection.Hand
			&& !(!card.Types.Contains( "QuickCast" ) && effect.When.Any( w => w.Op == "OP_Activate" )));

	/// <summary>"Hand", "Field", "Abyss"..., with an Aura's or Domain's Field effect called after its zone ("Aura").</summary>
	static string SectionName( CardDefinition card, CardEffect effect )
	{
		// "this card's Domain damage effect" (Twisted Garden, Niduus 2026-12-22): a field effect that deals damage, when the
		// card has more than one effect in that zone. "this card's Cast to the field effect" (Twisted Bloom): one that starts
		// when the card is Cast.
		if ( effect.Section == EffectSection.Field && card.Effects.Count( e => e.Section == EffectSection.Field && e.HasOperations && e.When.Count + e.Then.Count > 0 ) > 1 )
		{
			var zone = IsAura( card ) ? "Aura" : card?.Types.Contains( "Domain" ) == true ? "Domain" : "Field";
			if ( effect.When.Count == 1 && effect.When[0].Op == "OP_WhenCast" )
				return "Cast to the field";
			if ( effect.Then.Any( o => o.Op == "OP_DealDamage" ) )
				return zone + " damage";
		}
		if ( effect.Section == EffectSection.Field && IsAura( card ) )
			return "Aura";
		if ( effect.Section == EffectSection.Field && card?.Types.Contains( "Domain" ) == true )
			return "Domain";
		// "this card's Hand and tributed effects" (Kitharas Mordiael, game v0.8.159): a Persistent "When this card is
		// tributed" effect is named by what starts it.
		if ( effect.Section == EffectSection.Persistent && effect.When.Count == 1 && effect.When[0].Op == "OP_WhenTributed" )
			return "tributed";
		// "this card's Exclusive Fusion Cast once per turn" (Galacticus Trio, the Astral Dragon, game v0.8.160; Siaenar).
		if ( effect.Then.Any( o => o.Op == "OP_FusionCastSelf" && o.Params.GetValueOrDefault( "Exclusive" ) == "true" ) )
			return "Exclusive Fusion Cast";
		return effect.Section.ToString();
	}
}
