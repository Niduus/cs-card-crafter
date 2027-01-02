// Copyright (c) 2026 Niduus. All rights reserved.
using System.Globalization;
using System.Text.RegularExpressions;
using ChaosSpells.Cards;
using ChaosSpells.Rules;
using ChaosSpells.Rules.Blocks;

namespace CsCardCrafter.Core.Text;

/// <summary>
/// One block as card text, in the wording laws of the Unity build's oracle.md: digits for counts, count then magnitude
/// then kind then who ("you gain 2 250 damage Blades", "Give 1 -400 damage mantle to target enemy"), "%" for percent,
/// never "flat". Blocks with no rule here read as the game's own sentence (<see cref="Block.Text"/>), tidied.
/// </summary>
public static class OracleText
{
	/// <summary>Every card name in the game, once the cards are loaded: tells a whole card's name from a series name.</summary>
	public static HashSet<string> CardNames { get; set; } = new( StringComparer.OrdinalIgnoreCase );

	/// <summary>Whether a quoted name is a whole card ("Kitharas Mordiael") rather than a series ("Thousand Eyed").</summary>
	static bool WholeCard( string name ) => name.Contains( ' ' ) && (CardNames.Count == 0 || CardNames.Contains( name ));

	public static string Of( OperationBlock op )
	{
		var block = BlockRegistry.Get( op?.Op );
		if ( block is null )
			return op?.Op ?? "";
		var text = op.Op switch
		{
			"OP_GiveBoon" => Boon( block, op ),
			"OP_GiveOverTime" => OverTime( block, op ),
			// "Reveal the top card of your Main Deck: if it is not a Damage type card, Void it, then repeat this until ..."
			// (Infernity in Emptiness, game v0.8.215). On its own it has no payload; EffectWriter joins the blocks after it.
			"OP_RevealTopUntil" => block.Text( op ) + ", " + RevealTopUntilBlock.Tail( op ),
			"OP_Draw" => Draw( block, op ),
			// "Target caster mills 3" (Noxius, the Protector of the Unknown, game v0.8.259).
			"OP_Mill" => $"{Subject( block.Value( op, "Who" ) )} {Verb( block.Value( op, "Who" ), "mill" )} {block.Value( op, "Amount" )}",
			"OP_GainMana" => $"{Subject( block.Value( op, "Who" ) )} {Verb( block.Value( op, "Who" ), "gain" )} {block.Value( op, "Amount" )} {block.Value( op, "Mana" )} Mana",
			"OP_Heal" => $"{Subject( block.Value( op, "Who" ) )} {Verb( block.Value( op, "Who" ), "heal" )} {block.Value( op, "Amount" )}",
			// "When this card Thaws, you can detach any number of attachments from this card: deal X ..." (Glacier-Sealed Titan).
			"OP_DetachAnyNumber" => "you can detach any number of attachments from this card:",
			// "deal X Ice damage to all enemies (X = 500 per detached card)" (Glacier-Sealed Titan, game v0.8.169).
			"OP_DealDamage" when block.Value( op, "Amount" ) == "that many" && block.Number( op, "Per" ) > 1 =>
				$"Deal X {Mastery( block.Value( op, "Mastery" ) )}damage to {Object( block.Value( op, "Who" ) )} (X = {block.Value( op, "Per" )} per detached card)",
			// "they take 200 True Damage" (Screeching Cries, game v0.8.210), "take 700 True Damage": the game's own words.
			"OP_DealDamage" when block.Value( op, "True" ) == "true" => block.Text( op ),
			// "then deal 50% of that Ice damage to target ally" (Ice Shattering Discovery, game v0.8.392): the Percent blank.
			"OP_DealDamage" when ChaosSpells.Rules.Blocks.DealDamageBlock.PercentOf( op ) < 100 =>
				$"Deal {ChaosSpells.Rules.Blocks.DealDamageBlock.PercentOf( op )}% of {(block.Value( op, "Amount" ) == "that many" ? "that" : block.Value( op, "Amount" ))} {Mastery( block.Value( op, "Mastery" ) )}damage to {Object( block.Value( op, "Who" ) )}",
			"OP_DealDamage" => $"Deal {block.Value( op, "Amount" )} {Mastery( block.Value( op, "Mastery" ) )}damage to {Object( block.Value( op, "Who" ) )}",
			"OP_ApplyCrowdControl" => CrowdControl( block, op ),
			"OP_GainMend" => Mend( block.Value( op, "Who" ), block.Value( op, "Count" ) ),
			"OP_IfEnhanced" => block.Value( op, "Enhanced" ) == "false" ? "" : "If Enhanced:",
			"OP_IfMastery" => $"if your Mastery is {Mastery( block.Value( op, "Mastery" ) ).Trim()}",
			"OP_OnlyIfMastery" => $"If your Mastery is {Mastery( block.Value( op, "Mastery" ) ).Trim()}:",
			// "Then, if 1 or more of them are Duo-Mastery, you can Fusion Cast ..." (Crimes Against Kitharas, 2026-11-21):
			// a gate part way through that opens its own sentence and reads on into what it allows.
			"OP_OnlyIfThoseCastAre" => $"Then, if 1 or more of them are {block.Value( op, "Are" )},",
			"OP_Activate" => "",
			// A Quick Cast's own costs are paid as it is activated and never printed in its effect (Fast Hands, Overdose).
			"OP_PayQuickCastCost" => "",
			"OP_IfEnemyTurn" => "During an enemy's turn",
			"OP_DrawMirrorRestOfTurn" => "For the rest of this turn, whenever an enemy draws cards, you draw that many",
			// "During an enemy's turn, you can Enhance this card for 1 Darkness Mana: ..." (Overdose, game v0.8.106): the
			// writer adds the "you can" an activated cost gets.
			"OP_YouCanEnhance" => $"Enhance this card for {block.Value( op, "Amount" )} Darkness Mana",
			"OP_CombatPerCount" => CombatPerCount( block, op ),
			"OP_IfHaveCard" => HaveCard( block, op ),
			// "Tribute 1 of your Shields: Evade Cast ..." (Icesheet Glacier Gate, game v0.8.208): boons paid as a cost. An
			// Enhance Cast says "by tributing 3 of your Shields" (EffectWriter reads the game's own words for it).
			// "tribute 1 of your Shields", "Tribute up to 3 of your Shields" (Glacial Reflex, Meltwater, game v0.8.316).
			"OP_TributeBoons" => "Tribute" + Regex.Replace( block.Text( op ), "^(tributing|tribute)", "" ),
			"OP_SelectAndDraw" => SelectAndDraw( block, op ),
			"OP_FusionCastSelf" => FusionCastSelf( block, op ),
			"OP_AttachTargetCard" => block.Value( op, "Host" ) is { Length: > 0 } host && host != "this card"
				? $"Attach target card on the field to target \"{host}\" Fusion card you control" : "Attach target card on the field to this card as material",
			"OP_VoidMasteryCardFromAbyss" => $"Void 1 {Mastery( block.Value( op, "Mastery" ) )}card in your Abyss",
			"OP_RegisterVariableCostBoon" => VariableBoon( block, op ),
			"OP_CostDiscardMatching" => DiscardMatching( block, op ),
			"OP_GrantAnchored" => Grant( block, op, "Anchored" + (block.Number( op, "Rounds" ) > 0 ? $" {block.Value( op, "Rounds" )} Round{(block.Number( op, "Rounds" ) == 1 ? "" : "s")}" : "") ),
			// "Kitharas cards you control gain Frontline 2" (Kitharas Lamia, game v0.8.139): Frontline prints its Shields.
			"OP_GrantKeyword" => Grant( block, op, KeywordName( block.Value( op, "Keyword" ) )
				+ (block.Value( op, "Keyword" ) == "Frontline" ? " " + Math.Max( 1, block.Number( op, "Count" ) ) : "") ),
			"OP_ConvertBoons" => $"{(block.Value( op, "Select" ) == "Select" ? "Select and convert" : "Convert")} up to {block.Value( op, "Amount" )} {block.Value( op, "Percent" )} {Spaced( block.Value( op, "Kind" ) )}s on yourself",
			// "Tribute 1 or more of your Select flat Shields, paying 1 Light Mana each" (Ice Shattering Discovery, game v0.8.47).
			"OP_TributeFlatShields" => $"Tribute 1 or more of your {(block.Value( op, "Select" ) == "Select" ? "Select " : "")}flat Shields, paying 1 Light Mana each",
			"OP_NegateNameUntilDraw" => "Until the start of your next Draw Stage, cards with the same name as the voided card are negated"
				+ (block.Value( op, "Also" ) != "false" ? " (including cards with this card's name)" : ""),
			"OP_Anchored" when block.Value( op, "Turns" ) == "true" && block.Number( op, "Rounds" ) > 0
				=> $"Anchored {block.Value( op, "Rounds" )} turn{(block.Number( op, "Rounds" ) == 1 ? "" : "s")}",
			"OP_Anchored" => block.Number( op, "Rounds" ) > 0 ? $"Anchored {block.Value( op, "Rounds" )} Rounds" : "Anchored",
			"OP_Frontline" => block.Number( op, "Value" ) > 0 ? $"Frontline {block.Value( op, "Count" )} ({block.Value( op, "Value" )} each)" : $"Frontline {block.Value( op, "Count" )}",
			"OP_Exclusive" => "Exclusive: " + string.Join( ", ", block.Value( op, "Masteries" ).Split( '/', ',' ).Select( m => Title( Mastery( m.Trim() ).Trim() ) ).Where( m => m.Length > 0 ) ),
			"OP_IfSpiritUses" => block.Text( op ).Replace( "Activate only if ", "if " ),
			// Combat bonuses (card-description-revamps, 2026-11-20): "+9 per 1% HP you are missing" counts the attacker's
			// missing HP; "(x2 if their Mastery is Life)"; X counts every player's cards; the defender's count is "they have".
			// "Can only be Fusion Cast by its own effect or by "Kitharas Hexation"" (card-description-revamps B18).
			// 'Exclusive Fusion Cast: "Kitharas Hexation", using 2 or 3 other "Kitharas" Fusion cards you control, with their
			// attachments, as materials (Elude its Light Mana cost)' (Ahziael, game v0.8.159): the game's own words.
			// "..., then attach the detached cards to it" (Ahziael's Hand route, game v0.8.159): the writer adds the "then".
			"OP_AttachDetached" => "attach the detached cards to it",
			"OP_FusionCastOnlyBy" when block.Value( op, "Exclusive" ) == "true" => block.Text( op ),
			"OP_FusionCastOnlyBy" => "Can only be Fusion Cast by " + (block.Value( op, "Self" ) == "true" ? "its own effect or by " : "")
				+ string.Join( " or ", block.Value( op, "Names" ).Split( '|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ).Select( n => $"\"{n}\"" ) )
				// 'using a "Kitharas" Fusion card you control as material' (Kitharas Consumer, game v0.8.52).
				+ (block.Value( op, "Using" ).Trim() is { Length: > 0 } fusion ? $", using a \"{fusion}\" Fusion card you control as material" : ""),
			// "Choose one —\n1) ...\n2) ..." with each option on its own line (Umbra, the Ruler of Rulers, game v0.8.123).
			// "tribute 1 other Select card you control or take 500 Fire damage" in one line (Tyirius, game v0.8.281).
			"OP_Choice" when ChoiceBlock.Joined( op ) => ChoiceBlock.JoinedText( op ),
			"OP_Choice" => "Choose one —\n" + string.Join( "\n", ChoiceBlock.Options( op ).Select( ( o, i ) => $"{i + 1}) {o.Trim()}" ) ),
			"OP_CombatPerMissingHealth" => $"+{block.Value( op, "Amount" )} per 1% HP you are missing",
			"OP_DoubleCombatVsMastery" => block.Value( op, "Mastery" ) == DoubleVsMasteryBlock.ThisCards
				? "(x2 if their Mastery is one of this card's Masteries)"
				: $"(x2 if their Mastery is {Mastery( block.Value( op, "Mastery" ) ).Trim()})",
			// "(X = 400 + 50 per Embraced card in every Abyss)" (Grandmaster of the Abyssal Seal, game v0.8.160).
			"OP_CombatX" => $"(X = {block.Value( op, "Base" )} + {block.Value( op, "Per" )} per {Mastery( block.Value( op, "Mastery" ) )}card {block.Value( op, "Where" )})",
			// "(+200 per Mend you have)" (Sphinx of the Unspoken Riddle) counts your own.
			// "+150 per card Haunting them" (The Mourning Choir, game v0.8.169).
			"OP_CombatPerDefender" when block.Value( op, "Per" ) == ChaosSpells.Rules.Blocks.CombatPerDefenderBlock.Haunting => block.Text( op ).Trim( '(', ')' ),
			"OP_CombatPerDefender" => $"+{block.Value( op, "Amount" )} per {block.Value( op, "Per" )} {(block.Value( op, "Whose" ) == "you" ? "you" : "they")} have",
			_ => block.Text( op ),
		};
		return Tidy( text );
	}

	/// <summary>An on/off option's words: "non-Fusion " when on, nothing when off (never the word "true" or "false").</summary>
	static string Flag( Block block, OperationBlock op, string key, string words ) =>
		block.Value( op, key ) == "true" ? words + " " : "";

	/// <summary>A card name in quotes followed by a space, or nothing when the block names no card.</summary>
	static string Named( Block block, OperationBlock op ) =>
		block.Value( op, "Name" ) is { Length: > 0 } name ? Block.QuotedNames( name ) + " " : "";

	/// <summary>"+1000 per non-Fusion "Yharon" card on your field and in your Abyss", "+50 per attached card", "+60 per card revealed during its Fusion Cast".</summary>
	static string CombatPerCount( Block block, OperationBlock op )
	{
		// "+600 per differently named non-Fusion "Yharon" card" (Yharim the Fallen, game v0.8.161): copies of one name count once.
		var each = $"+{block.Value( op, "Amount" )} per {Flag( block, op, "Distinct", "differently named" )}";
		// "+100 per Death card in your Abyss" (Charon the Unpaid Ferryman): cards of a Mastery.
		var mastery = block.Value( op, "Mastery" ) is { Length: > 0 } m ? Mastery( m ).Trim() + " " : "";
		var card = $"{Flag( block, op, "NonFusion", "non-Fusion" )}{Flag( block, op, "Duo", "Duo-Mastery" )}{mastery}{Named( block, op )}card";
		// "+125 per card of the Declared Mastery in every Abyss and Void" (The Loyal Phoenix, game v0.8.456).
		if ( block.Value( op, "Declared" ) == "true" )
			card += " of the Declared Mastery";
		return block.Value( op, "Where" ) switch
		{
			// "+400 per card you Possess" (Marionette Sovereign, game v0.8.169).
			CombatPerCountBlock.Possessed => each + "card you Possess",
			CombatPerCountBlock.Attached => each + "attached " + card,
			CombatPerCountBlock.Revealed => each + card + " revealed during its Fusion Cast",
			CombatPerCountBlock.YourAbyss => each + card + " in your Abyss",
			CombatPerCountBlock.EveryFieldAndAbyss => each + card + " on the field and in any Abyss",
			CombatPerCountBlock.EveryAbyss => each + card + " in every Abyss",
			// "+100 per card in every Abyss and Void" (Twisted Bloom, Niduus 2026-12-22).
			CombatPerCountBlock.EveryAbyssAndVoid => each + card + " in every Abyss and Void",
			// As the game's cards print it (Kitharas Mordiael, 2026-11-22).
			_ => each + card + " on your field and in your Abyss",
		};
	}

	/// <summary>"you have a non-Fusion "Kitharas" Damage type card on the field or in your hand".</summary>
	static string HaveCard( Block block, OperationBlock op )
	{
		// 'While you control "The Loyal Phoenix"', 'While this card and "The Loyal Phoenix" are in your Abyss' (Phoenix
		// Strike, game v0.8.527): a whole card's name reads as that card.
		if ( block.Value( op, "Whole" ) == "true" && block.Value( op, "Where" ) is ChaosSpells.Rules.Blocks.IfHaveCardBlock.YouControl or "Abyss" )
			return block.Text( op );
		// 'anyone controls a "Creation Dragon" card' (Recreation of a Creation Dragon, game v0.8.160).
		// 'While no one controls a "Creation Dragon" card' (Recreation of a Creation Dragon, game v0.8.231).
		if ( block.Value( op, "Where" ) is ChaosSpells.Rules.Blocks.IfHaveCardBlock.AnyoneControls or ChaosSpells.Rules.Blocks.IfHaveCardBlock.NoOneControls )
			return block.Text( op );
		// 'if you control another "Icesheet" card' (Icesheet Whitewolf, game v0.8.208): the writer adds the "if".
		if ( block.Value( op, "Where" ) == ChaosSpells.Rules.Blocks.IfHaveCardBlock.YouControl )
			return block.Text( op ).StartsWith( "if ", StringComparison.Ordinal ) ? block.Text( op )[3..] : block.Text( op );
		var type = block.Value( op, "Type" ) is { Length: > 0 } t ? t + " type " : "";
		var where = block.Value( op, "Where" ) == "Abyss" ? "in your Abyss" : "on the field or in your hand";
		const string article = "a"; // printed cards say "a" whether or not this card itself counts
		return $"you have {article} {Flag( block, op, "NonFusion", "non-Fusion" )}{Named( block, op )}{type}card {where}";
	}

	/// <summary>
	/// 'Select and Draw 2 "Kitharas" cards of different Card Types from your Deck', 'Select and Draw 1 card that mentions
	/// "Light Mana" from your Deck (excluding "Burning Mana")'. "Deck" alone means either deck (Niduus, 2026-11-02).
	/// </summary>
	static string SelectAndDraw( Block block, OperationBlock op )
	{
		var kind = block.Value( op, "Kind" ) switch
		{
			"Fusion" => "Fusion ", "Fusion or Cast" => "Fusion or Cast type ", "non-Fusion" => "non-Fusion ",
			// 'Select and Draw 1 Damage type "Creation Dragon" card' (Recreation of a Creation Dragon, game v0.8.231).
			"Damage type" => "Damage type ",
			// "Select and Draw 1 Darkness Enhanced card from your Side Deck" (Umbral Wellspring, Beckon, game v0.8.396).
			"Darkness Enhanced" => "Darkness Enhanced ",
			// 'Select and Draw 1 "Thousand Eyed" Cast or Quick Cast card' (Thousand Eyed Watcher, game v0.8.179).
			_ => "",
		};
		// 'Select and Draw 1 "Thousand Eyed" Cast or Quick Cast card' (Thousand Eyed Watcher, game v0.8.179): these kinds
		// follow the name.
		var after = block.Value( op, "Kind" ) is "Cast or Quick Cast" or "Quick Cast" ? block.Value( op, "Kind" ) + " " : "";
		var mentions = block.Value( op, "Mentions" ) is { Length: > 0 } m ? $" that mentions \"{m}\"" : "";
		// "1 Myth card that does not apply Crowd Control" (Sphinx of the Unspoken Riddle, balance pass, game v0.8.230).
		if ( block.Value( op, "NoCrowdControl" ) == "true" )
			mentions += " that does not apply Crowd Control";
		var distinct = block.Value( op, "Distinct" ) == "true" ? " of different Card Types" : "";
		var pile = block.Value( op, "Pile" ) switch
		{
			"Deck" or "Deck or Side Deck" => "your Deck",
			"Main Deck" => "your Main Deck",
			"Side Deck" => "your Side Deck",
			"Abyss or Deck" => "your Abyss or Deck",
			"Any" => "your Deck or Abyss",
			var other => "your " + other,
		};
		// "Select and Draw 1 card with that card's name from your Deck" (Nyxara the Maledictus, game v0.8.403): the name of
		// the card the condition before it found.
		if ( block.Value( op, "NameOfYours" ) == "true" )
			return $"Select and Draw {block.Value( op, "Amount" )} card with that card's name from {pile}";
		// "... (Excluding this card)": the search leaves out its own card by name (Niduus 2026-12-01, wording audit 2026-12-09).
		var except = block.Value( op, "Except" ) is { Length: > 0 } x
			? " (Excluding this card)" : "";
		// 'Select and Draw 1 "Phoenix" card from your Deck (Excluding "The Loyal Phoenix" and this card)' (Revival of the
		// Phoenix, Niduus 2026-12-31): other names left out as well as this card.
		var excludingBoth = except.Length > 0 && block.Value( op, "Excluding" ) == "true";
		if ( excludingBoth )
			except = $" (Excluding {string.Join( " and ", block.Value( op, "Except" ).Split( '|' ).Select( n => $"\"{n.Trim()}\"" ) )} and this card)";
		// A whole card's name ("Kitharas Mordiael", or several split by |) reads as that card: 'Select and Draw 1
		// "Kitharas Mordiael" or "Kitharas Sentence" from your Main Deck' (game v0.8.52).
		var name = block.Value( op, "Name" );
		if ( name.Length > 0 && name.Split( '|' ).All( n => WholeCard( n.Trim() ) ) && kind.Length == 0 && after.Length == 0 && mentions.Length == 0 && distinct.Length == 0 && block.Value( op, "Duo" ) != "true" )
		{
			var names = string.Join( " or ", name.Split( '|' ).Select( n => $"\"{n.Trim()}\"" ) );
			// A pick from the Abyss is targeting (Niduus 2026-12-03); "Select and Draw" is for the Deck (wording audit 2026-12-09).
			return pile == "your Abyss"
				? $"Return {block.Value( op, "Amount" )} target {names} card from your Abyss to your hand"
								// 'Draw 1 "The Loyal Phoenix" from your Deck or Abyss' (Niduus 2026-12-31): a whole card's name reads "Draw 1
				// "X"", which works the same as Select and Draw; "Select and Draw" is for broader names ('1 "Kitharas" card').
				: $"Draw {block.Value( op, "Amount" )} {names} from {pile}{except}";
		}
		// "1 card with a listed cost of 7 Light Mana" (Kitharas Umbella, game v0.8.140).
		var cost = block.Number( op, "ExactLight" ) > 0 ? $" with a listed cost of {block.Number( op, "ExactLight" )} Light Mana"
			// "1 Embraced card with a listed cost of 6 or less Light Mana" (Grandmaster of the Abyssal Seal, game v0.8.160).
			: block.Number( op, "MaxLight" ) > 0 ? $" with a listed cost of {block.Number( op, "MaxLight" )} or less Light Mana" : "";
		// "1 card with Crescendo" (Overture of Souls, game v0.8.169).
		var keyword = block.Value( op, "Keyword" ) is { Length: > 0 } kw ? $" with {kw}" : "";
		var main = pile == "your Abyss" && except.Length == 0
			? $"Return {block.Value( op, "Amount" )} target {kind}{Flag( block, op, "Duo", "Duo-Mastery" )}{Mastery( block.Value( op, "Mastery" ) )}{Named( block, op )}{after}card{keyword}{cost}{distinct}{mentions} from your Abyss to your hand"
			// "up to 3 differently named "Phoenix" Quick Cast cards" (Taming the Phoenix, Niduus 2026-12-31).
			: $"Select and Draw {(block.Value( op, "UpTo" ) == "true" ? "up to " : "")}{block.Value( op, "Amount" )} {(block.Value( op, "DifferentNames" ) == "true" ? "differently named " : "")}{kind}{Flag( block, op, "Duo", "Duo-Mastery" )}{Mastery( block.Value( op, "Mastery" ) )}{Named( block, op )}{after}card{keyword}{cost}{distinct}{mentions} from {pile}{except}";
		// "up to 3 differently named "Phoenix" Quick Cast cards": too many words before "card" for Tidy's plural.
		if ( block.Value( op, "DifferentNames" ) == "true" && block.Number( op, "Amount" ) > 1 )
			main = Regex.Replace( main, @"(differently named .*?\bcard)\b(?!s)", "$1s" );
		// '... from your Deck or Abyss that were not Cast or activated this turn' (Phoenix Domain, Niduus 2027-01-01).
		if ( block.Value( op, "Fresh" ) == "true" )
			main += block.Number( op, "Amount" ) > 1 ? " that were not Cast or activated this turn" : " that was not Cast or activated this turn";
		// "(Excluding this card)" and an optional draw: 'you can Select and Draw 1 "Thousand Eyed" card from your Main Deck
		// (Excluding this card)' (Spawn of the Thousand Eyed, game v0.8.179).
		// 'Select and Draw 1 "Twisted" card, or 1 card with this card's Declared name, from your Deck or Abyss' (Twisted Bloom,
		// Niduus 2026-12-22).
		if ( block.Value( op, "OrDeclared" ) == "true" && main.EndsWith( " from " + pile, StringComparison.Ordinal ) )
			main = main[..^(" from " + pile).Length] + ", or 1 card with this card's Declared name, from " + pile;
		// "Select and Draw 1 card of the opposite Mastery from your Deck (Ice for a Fire card, Fire for an Ice card)" (Twin
		// Conflictions, game v0.8.423): the opposite of the Voided card's Mastery.
		if ( block.Value( op, "OppositeVoided" ) == "true" && main.EndsWith( " from " + pile, StringComparison.Ordinal ) )
			main = main[..^(" from " + pile).Length].Replace( " card", " card of the opposite Mastery" ) + " from " + pile
				+ " (" + string.Join( ", ", ChaosSpells.Rules.Blocks.SelectAndDrawBlock.Opposites.SelectMany( p => new[] { $"{p.B} for {Article( p.A )} {p.A} card", $"{p.A} for {Article( p.B )} {p.B} card" } ) ) + ")";
		if ( block.Value( op, "Excluding" ) == "true" && !excludingBoth )
			main += " (Excluding this card)";
		if ( block.Value( op, "Optional" ) == "true" )
			main = "you can " + main;
		// Umbra (game v0.8.103): '; if you have none, Select and Draw 1 card from your Side Deck instead and take 700 True Damage'.
		if ( block.Value( op, "Fallback" ) == "true" )
		{
			main += $"; if you have none, Select and Draw {block.Value( op, "Amount" )} card from {pile} instead";
			if ( int.TryParse( block.Value( op, "FallbackDamage" ), out var hurt ) && hurt > 0 )
				main += $" and take {hurt} True Damage";
		}
		// "... from your Deck that shares a Mastery with the Voided card" (Amblawhale, game v0.8.148).
		if ( block.Value( op, "SharesVoided" ) == "true" )
			main += " that shares a Mastery with the Voided card";
		// "... from your Deck that shares a name with the revealed card (Excluding copies of the revealed card)" (Last Wishes
		// from Beyond, game v0.8.325): copies of the card the COST revealed never fit.
		if ( block.Value( op, "SharesRevealed" ) == "true" )
			main += " that shares a name with the revealed card (Excluding copies of the revealed card)";
		// "... from your Side Deck that lists the revealed card's name, series or keyword for its Fusion Cast" (Kindred
		// Summons, game v0.8.396): a Fusion card that lists the hand card the COST revealed.
		if ( block.Value( op, "ListsRevealed" ) == "true" )
			main += " that lists the revealed card's name, series or keyword for its Fusion Cast";
		// Ymir the Unsanctioned Ruler (game v0.8.110): '; if you have none, Void this card'.
		if ( block.Value( op, "IfNone" ) == "Void this card" )
			main += "; if you have none, Void this card";
		return main;
	}

	/// <summary>
	/// "Fusion Cast this card from your hand by revealing 1 Fire card and 1 Crimson card in your hand (using them as
	/// Materials)", 'by revealing 1 other "Kitharas" card in your hand (not used as Materials)', "by revealing cards whose
	/// combined Light Mana cost is 7 or more", "by revealing all other cards in your hand".
	/// </summary>
	static string FusionCastSelf( Block block, OperationBlock op )
	{
		// 'Exclusive Fusion Cast: Reveal this card and 2 other "Spawn" cards in your hand, Fusion Cast this card' (Siaenar).
		if ( block.Value( op, "Exclusive" ) == "true" )
			return block.Text( op );
		// 'during either player's turn, except during Combat, using 2 Shadow cards, including 1 or more "Thousand Eyed"
		// cards, from your hand, field and/or Abyss as materials' (Malundus All-Seeing Thousand Eyed Dragon, game v0.8.179).
		if ( block.Value( op, "Including" ).Length > 0 || block.Value( op, "AnyTurn" ) == "true" )
			return block.Text( op );
		// "Fusion Cast this card from your hand by revealing it, using 1 other card from your hand or 1 Mythic card on any
		// field as material" (Phantasmal Beast - Ariseheart, game v0.8.252): the second way prints in the game's words.
		if ( block.Value( op, "OrRarity" ).Trim().Length > 0 )
			return block.Text( op );
		// A card never Fusion Casts itself from the Side Deck (Niduus, 2026-11-20).
		const string from = "your hand";
		// 'using 1 "Knight" and 1 "Dragon" card from your hand or field as materials' (The All-Inspiring Nyxara, game v0.8.68),
		// the form Ahziael prints ("using 1 Fire and 1 Crimson card from your hand as materials").
		var names = block.Value( op, "Names" ).Split( ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ).ToList();
		// The Fusion blend set (game v0.8.169): "1 card with Incubate", "1 Frozen card you control", "1 Blade, Shield,
		// Mantle or Trap type card", "2 Shadow and/or Spectre cards", materials from your hand or Abyss.
		if ( block.Value( op, "Kinds" ).Trim().Length > 0 || block.Value( op, "MaterialsFrom" ) == "Hand or Abyss"
			|| block.Value( op, "Masteries" ).Contains( '/' ) || (block.Number( op, "Count" ) > 0 && block.Value( op, "Masteries" ).Trim().Length > 0)
			// "using 2 other cards from your hand as materials" (Siaenar, Protector of Spawns, game v0.8.250): any cards,
			// written in the house form once the block names where its materials come from.
			|| (block.Number( op, "Count" ) > 0 && op.Params.ContainsKey( "MaterialsFrom" ) && block.Value( op, "Named" ).Trim().Length == 0
				&& block.Number( op, "MinLight" ) == 0 && block.Value( op, "AllHand" ) != "true") )
			return BlendedMaterials( block, op, names );
		// 'using 2 "Albetta" cards from your hand and/or field as materials' (Albetta, Mother of Shades, game v0.8.380): the
		// same name twice reads as a count.
		if ( names.Count > 1 && names.Distinct( StringComparer.OrdinalIgnoreCase ).Count() == 1 && block.Value( op, "Masteries" ).Trim().Length == 0 )
		{
			var where = block.Value( op, "MaterialsFrom" ) == "Hand or Field" ? "your hand and/or field" : "your hand";
			return $"Fusion Cast this card from {from}, using {names.Count} {Block.QuotedNames( names[0] )} cards from {where} as materials";
		}
		if ( names.Count > 0 || block.Value( op, "MaterialsFrom" ) == "Hand or Field" )
		{
			// Names before Masteries: 'using 1 "Dragon" and 1 Ice card' (Frostbrood Wyrm, game v0.8.169).
			var each = names.Select( Block.QuotedNames ).Concat( block.Value( op, "Masteries" ).Split( ',', '/' ).Select( m => Mastery( m.Trim() ).Trim() ).Where( m => m.Length > 0 ) )
				.Select( n => "1 " + n ).ToList();
			var where = block.Value( op, "MaterialsFrom" ) == "Hand or Field" ? "your hand or field" : "your hand";
			var list = each.Count == 1 ? each[0] : string.Join( ", ", each.Take( each.Count - 1 ) ) + " and " + each[^1];
			// One material reads "as material": 'using 1 "Nyxara" or "Yharon" card from your hand as material' (Yharim
			// the Inspired Defender, game v0.8.111); "Nyxara|Yharon" is one material of either name.
			return $"Fusion Cast this card from {from}, using {list} card from {where} as material{(each.Count == 1 ? "" : "s")}";
		}
		var reveals = new List<string>();
		if ( block.Value( op, "AllHand" ) == "true" )
			reveals.Add( "all other cards in your hand" );
		var masteries = block.Value( op, "Masteries" ).Split( ',', '/' ).Select( m => Mastery( m.Trim() ).Trim() ).Where( m => m.Length > 0 ).ToList();
		var parts = masteries.Select( m => $"1 {m} card" ).ToList();
		if ( block.Value( op, "Named" ) is { Length: > 0 } named )
		{
			var count = Math.Max( 1, (int)block.Number( op, "NamedCount" ) );
			var orMore = block.Value( op, "NamedOrMore" ) == "true";
			var light = block.Number( op, "ExactLight" ) > 0 ? $"{block.Value( op, "ExactLight" )} Light Mana " : "";
			parts.Add( count == 1 && !orMore && light.Length == 0
				? $"1 other \"{named}\" card"
				: $"{(light.Length > 0 && count < Words.Length ? Words[count] : count.ToString())}{(orMore ? " or more" : "")} {light}\"{named}\" card{(count == 1 && !orMore ? "" : "s")}" );
		}
		if ( block.Number( op, "Count" ) > 0 )
			parts.Add( $"{block.Value( op, "Count" )} other cards" );
		if ( parts.Count > 0 )
			reveals.Add( (parts.Count == 1 ? parts[0] : string.Join( ", ", parts.Take( parts.Count - 1 ) ) + " and " + parts[^1]) + " in your hand" );
		if ( block.Number( op, "MinLight" ) > 0 )
			reveals.Add( $"cards in your hand whose combined Light Mana cost is {block.Value( op, "MinLight" )} or more" );
		var how = reveals.Count == 0 ? "" : " by revealing " + string.Join( " and ", reveals );
		var material = reveals.Count == 0 ? "" : block.Value( op, "Keep" ) == "true" ? " (not used as Materials)" : " (using them as Materials)";
		var immunity = block.Value( op, "ImmunityIf" ) is { Length: > 0 } spawn ? $". If one of them is a \"{spawn}\" card, you gain Immunity 1" : "";
		return $"Fusion Cast this card from {from}{how}{material}{immunity}";
	}

	/// <summary>
	/// 'using 1 card with Incubate and 1 Life card from your hand as materials', 'using 2 cards with Haunt from your hand or
	/// Abyss', 'using 2 Shadow and/or Spectre cards', 'using 1 Frozen card you control and 1 Ice card from your hand',
	/// 'using 1 Shadow card and 1 other card' (the Fusion blend set, game v0.8.169). Kinds come first, then Masteries,
	/// names and other cards; the same material twice reads "2 cards with Haunt".
	/// </summary>
	static string BlendedMaterials( Block block, OperationBlock op, List<string> names )
	{
		static IEnumerable<string> Split( string text ) => text.Split( ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
		var kinds = Split( block.Value( op, "Kinds" ) ).ToList();
		var frozen = kinds.Count( k => k.Equals( "Frozen", StringComparison.OrdinalIgnoreCase ) );
		// Each material as (count, singular, plural).
		var items = new List<(int N, string One, string Many)>();
		void Add( string one, string many )
		{
			var at = items.FindIndex( x => x.One == one );
			if ( at >= 0 ) items[at] = (items[at].N + 1, one, many);
			else items.Add( (1, one, many) );
		}
		foreach ( var kind in kinds.Where( k => !k.Equals( "Frozen", StringComparison.OrdinalIgnoreCase ) ) )
		{
			if ( kind.Equals( "Boon", StringComparison.OrdinalIgnoreCase ) )
				Add( "Blade, Shield, Mantle or Trap type card", "Blade, Shield, Mantle or Trap type cards" );
			else
				Add( $"card with {kind}", $"cards with {kind}" );
		}
		foreach ( var mastery in Split( block.Value( op, "Masteries" ) ) )
		{
			var either = mastery.Split( '/', StringSplitOptions.RemoveEmptyEntries ).Select( m => Mastery( m.Trim() ).Trim() ).Where( m => m.Length > 0 ).ToList();
			var one = either.Count <= 1 ? string.Concat( either ) : string.Join( ", ", either.Take( either.Count - 1 ) ) + " or " + either[^1];
			var many = either.Count <= 1 ? string.Concat( either ) : string.Join( ", ", either.Take( either.Count - 1 ) ) + " and/or " + either[^1];
			Add( $"{one} card", $"{many} cards" );
		}
		foreach ( var name in names )
			Add( $"{Block.QuotedNames( name )} card", $"{Block.QuotedNames( name )} cards" );
		if ( block.Number( op, "Count" ) is var others and > 0 )
			items.Add( ((int)others, "other card", "other cards") );
		var words = items.Select( x => x.N == 1 ? $"1 {x.One}" : $"{x.N} {x.Many}" ).ToList();
		var where = block.Value( op, "MaterialsFrom" ) switch
		{
			"Hand or Field" => "your hand or field",
			"Hand or Abyss" => "your hand or Abyss",
			_ => "your hand",
		};
		var list = words.Count == 0 ? "" : (words.Count == 1 ? words[0] : string.Join( ", ", words.Take( words.Count - 1 ) ) + " and " + words[^1]) + $" from {where}";
		if ( frozen > 0 )
			list = (frozen == 1 ? "1 Frozen card you control" : $"{frozen} Frozen cards you control") + (list.Length > 0 ? " and " + list : "");
		var total = items.Sum( x => x.N ) + frozen;
		return $"Fusion Cast this card from your hand, using {list} as material{(total == 1 ? "" : "s")}";
	}

	/// <summary>"Give one ? damage Blade to target ally (? = 35 per Light Mana paid)", "(? = 2 per 1% HP paid)".</summary>
	static string VariableBoon( Block block, OperationBlock op )
	{
		var per = block.Value( op, "Per" ) switch
		{
			"Health percent" or "HealthPercent" => "1% HP",
			"Health" => "HP",
			var mana => $"{mana} Mana",
		};
		var percent = block.Value( op, "Percent" ) is { Length: > 0 } ? "%" : "";
		// Mantles take away, so they print negative: "Give one -? healing Mantle" (Healing Mantle).
		var sign = block.Value( op, "Kind" ).Contains( "Mantle", StringComparison.OrdinalIgnoreCase ) ? "-" : "";
		return $"Give 1 {sign}?{percent} {Mastery( block.Value( op, "Mastery" ) )}{BoonNoun( block.Value( op, "Kind" ), false )} to {Object( block.Value( op, "Who" ) )} (? = {block.Value( op, "Scale" )} per {per} paid)";
	}

	/// <summary>'discard 1 Select non-"Kitharas" Crimson or Life card'.</summary>
	static string DiscardMatching( Block block, OperationBlock op )
	{
		var except = block.Value( op, "Except" ) is { Length: > 0 } e ? $"non-\"{e}\" " : "";
		// "discard 1 other "Thousand Eyed" card" (Thousand Eyed Rootgaze, game v0.8.416): the game block writes it.
		if ( block.Value( op, "Name" ) is { Length: > 0 } )
			return block.Text( op );
		// "discard 1 other Shadow card" (Thousand Eyed Watcher, game v0.8.179).
		if ( block.Value( op, "Other" ) == "true" )
			return $"discard {block.Value( op, "Amount" )} other Select {except}{Masteries( block.Value( op, "Mastery" ) )}card";
		return $"discard {block.Value( op, "Amount" )} Select {except}{Masteries( block.Value( op, "Mastery" ) )}card";
	}

	/// <summary>'Damage type "Kitharas" cards you control of your Mastery gain Anchored 3'.</summary>
	static string Grant( Block block, OperationBlock op, string what )
	{
		var type = block.Value( op, "Type" ) is { Length: > 0 } t ? t + " type " : "";
		var mastery = block.Value( op, "YourMastery" ) == "true" ? " of your Mastery" : "";
		return $"{type}{Named( block, op )}cards you control{mastery} gain {what}";
	}

	static string KeywordName( string id ) => id switch { "FinalWill" => "Final Will", _ => id };

	/// <summary>"HealingMantle" reads "healing Mantle", "LifestealBlade" reads "Lifesteal Blade".</summary>
	static string Spaced( string kind ) => kind switch
	{
		"HealingMantle" => "healing Mantle",
		"LifestealMantle" => "lifesteal Mantle",
		"HealingBlade" => "Healing Blade",
		"LifestealBlade" => "Lifesteal Blade",
		"Mantle" => "damage Mantle",
		_ => kind,
	};

	/// <summary>"Crimson or Life " from "Crimson/Life"; nothing for none.</summary>
	static string Masteries( string value )
	{
		var list = (value ?? "").Split( '/', ',' ).Select( m => Mastery( m.Trim() ).Trim() ).Where( m => m.Length > 0 ).ToList();
		return list.Count == 0 ? "" : (list.Count == 1 ? list[0] : string.Join( ", ", list.Take( list.Count - 1 ) ) + " or " + list[^1]) + " ";
	}

	/// <summary>"Give 1 -400 damage mantle to target enemy", "you gain 3 100 Shields", "Allies gain 3 300 damage Blades".</summary>
	static string Boon( Block block, OperationBlock op )
	{
		var kind = block.Value( op, "Kind" );
		var count = block.Value( op, "Count" );
		var amount = block.Value( op, "Amount" );
		var percent = block.Value( op, "Percent" );
		var who = block.Value( op, "Who" );
		var many = count != "1";
		var noun = BoonNoun( kind, many );
		var damp = kind.EndsWith( "Mantle" );
		var size = string.IsNullOrEmpty( amount ) ? "" : (damp && !amount.StartsWith( '-' ) ? "-" : "") + amount + (string.IsNullOrEmpty( percent ) ? "" : "%") + " ";
		var mastery = Mastery( block.Value( op, "Mastery" ) );
		var what = $"{count} {size}{mastery}{noun}";
		var text = Gains( who ) ? $"{Subject( who )} {Verb( who, "gain" )} {what}" : $"Give {what} to {Object( who )}";
		// "You gain one 1000 Shield, or two 1000 Shields if your HP is 50% or less of your max HP" (Spectral Bulwark, game v0.8.169).
		if ( block.Value( op, "LowCount" ) is { Length: > 0 } low && block.Value( op, "LowHealth" ) is { Length: > 0 } lowHp )
			text += $", or {low} {size}{mastery}{BoonNoun( kind, low != "1" )} if your HP is {lowHp}% or less of your max HP";
		// "If you have 50% HP or less, you gain one 500 Crimson damage Blade" (the block checks its caster's HP).
		return block.Value( op, "IfHealthAtMost" ) is { Length: > 0 } atMost ? $"If you have {atMost}% HP or less, {text}" : text;
	}

	/// <summary>
	/// What a Boon or Overtime block gives, without who gets it: "one -400 damage Mantle", "two 400 Fire Damage Overtime
	/// (4 rounds)". The Combat line lists these together for one player ("550 Ice damage and one -400 damage Mantle to
	/// target enemy"). Empty for other blocks and for boons that only come under a condition.
	/// </summary>
	public static string Item( OperationBlock op )
	{
		var block = BlockRegistry.Get( op?.Op );
		if ( block is null )
			return "";
		if ( op.Op == "OP_GiveBoon" && block.Value( op, "IfHealthAtMost" ).Length == 0 )
		{
			var kind = block.Value( op, "Kind" );
			var count = block.Value( op, "Count" );
			var amount = block.Value( op, "Amount" );
			var size = string.IsNullOrEmpty( amount ) ? "" : (kind.EndsWith( "Mantle" ) && !amount.StartsWith( '-' ) ? "-" : "") + amount + (block.Value( op, "Percent" ).Length > 0 ? "%" : "") + " ";
			return Tidy( $"{count} {size}{Mastery( block.Value( op, "Mastery" ) )}{BoonNoun( kind, count != "1" )}" );
		}
		if ( op.Op == "OP_GiveOverTime" )
			return Tidy( OverTimeWhat( block, op ) );
		return "";
	}

	/// <summary>Who a Boon or Overtime block gives to ("target enemy", "you"), or empty for other blocks.</summary>
	public static string ItemWho( OperationBlock op ) =>
		op?.Op is "OP_GiveBoon" or "OP_GiveOverTime" && BlockRegistry.Get( op.Op ) is { } block ? block.Value( op, "Who" ) : "";

	/// <summary>"Stun them for 1 round": a crowd control on the player the sentence already names.</summary>
	public static string CrowdControlOn( OperationBlock op, string whom )
	{
		var block = BlockRegistry.Get( op.Op );
		var rounds = Math.Max( 1, block.Number( op, "Rounds" ) );
		return $"{CrowdControlVerb( block, op )} {whom} for {rounds} {(rounds == 1 ? "round" : "rounds")}";
	}

	/// <summary>A boon kind as printed: Mantles are Damps and name their kind ("damage mantle"), Blades name theirs unless plain damage.</summary>
	static string BoonNoun( string kind, bool many )
	{
		var noun = kind switch
		{
			"Blade" => "damage Blade",
			"Mantle" => "damage Mantle",
			"HealingMantle" => "healing Mantle",
			"LifestealMantle" => "lifesteal Mantle",
			"HealingBlade" => "Healing Blade",
			"LifestealBlade" => "Lifesteal Blade",
			_ => kind,
		};
		return many ? noun + "s" : noun;
	}

	/// <summary>"you gain 1 Mend", "allies gain 1 Mend", "Give 2 Mends to target ally".</summary>
	static string Mend( string who, string count )
	{
		var what = count == "1" || string.IsNullOrEmpty( count ) ? "1 Mend" : $"{count} Mends";
		return Gains( who ) ? $"{Subject( who )} {Verb( who, "gain" )} {what}" : $"Give {what} to {Object( who )}";
	}

	/// <summary>"you gain 1 200 Heal Overtime for 3 rounds" (Heal Overtime never has a Mastery), "give 2 400 Fire Damage Overtime to target enemy for 3 rounds".</summary>
	static string OverTime( Block block, OperationBlock op )
	{
		var who = block.Value( op, "Who" );
		var heal = block.Value( op, "Heal" ) == "true";
		var what = OverTimeWhat( block, op );
		return heal && Gains( who ) ? $"{Subject( who )} {Verb( who, "gain" )} {what}" : $"Give {what} to {Object( who )}";
	}

	/// <summary>"one 90 Spectre Damage Overtime (4 rounds, +90 each round)"; "(X = 25 per Light Mana they have)" when it grows with the defender's Light Mana.</summary>
	static string OverTimeWhat( Block block, OperationBlock op )
	{
		var heal = block.Value( op, "Heal" ) == "true";
		var rounds = block.Number( op, "Rounds" );
		var increase = block.Number( op, "Increase" );
		var per = block.Number( op, "PerDefenderLight" );
		var amount = per != 0 ? "X" : block.Value( op, "Amount" );
		var time = $"({rounds} {(rounds == 1 ? "round" : "rounds")}" + (increase != 0 ? $", +{increase} each round" : "") + ")";
		var x = per != 0 ? $" (X = {(block.Number( op, "Amount" ) != 0 ? block.Value( op, "Amount" ) + " + " : "")}{per} per Light Mana they have)" : "";
		return $"{block.Value( op, "Count" )} {amount} {(heal ? "" : Mastery( block.Value( op, "Mastery" ) ))}{(heal ? "Heal" : "Damage")} Overtime {time}{x}";
	}

	static string Draw( Block block, OperationBlock op )
	{
		var who = block.Value( op, "Who" );
		var deck = block.Value( op, "Deck" );
		var from = string.IsNullOrEmpty( deck ) || deck == "Deck" ? "" : $" from your {deck}";
		return $"{Subject( who )} {Verb( who, "draw" )} {block.Value( op, "Amount" )} card{from}";
	}

	static string CrowdControl( Block block, OperationBlock op )
	{
		// Every crowd control says how long it lasts, one round too (card-description-revamps A2): "Stun target enemy for 1 round".
		var rounds = Math.Max( 1, block.Number( op, "Rounds" ) );
		return $"{CrowdControlVerb( block, op )} {Object( block.Value( op, "Who" ) )} for {rounds} {(rounds == 1 ? "round" : "rounds")}";
	}

	static string CrowdControlVerb( Block block, OperationBlock op ) =>
		block.Value( op, "Kind" ) switch { "Marked" => "Mark", "Confusion" => "Confuse", var kind => kind };

	/// <summary>Whether a grant to <paramref name="who"/> reads "X gain..." (self and all-player grants) rather than "Give ... to X".</summary>
	static bool Gains( string who ) => who is Who.You or Who.Allies or Who.Everyone;

	static string Subject( string who ) => who switch
	{
		Who.You or "" or null => "you",
		Who.Allies => "allies",
		_ => who,
	};

	static string Object( string who ) => who is Who.You or "" or null ? "yourself" : who;

	/// <summary>"you gain", "target enemy gains": third person for one other player.</summary>
	static string Verb( string who, string verb ) => who is Who.TargetEnemy or Who.TargetAlly or Who.TargetCaster or Who.TriggerController or Who.Everyone ? verb + "s" : verb;

	/// <summary>
	/// A mill that counts one card type, then damage "that many" times (game v0.8.259): "target enemy mills 1, and if it
	/// is a Damage type card, they take 300 Shadow damage" (one card), or "..., then they take 300 Shadow damage for each
	/// Damage type card milled this way". Empty when the two blocks are not that pair.
	/// </summary>
	public static string MillThenDamage( OperationBlock mill, OperationBlock damage )
	{
		var m = BlockRegistry.Get( mill?.Op );
		var d = BlockRegistry.Get( damage?.Op );
		if ( mill?.Op != "OP_Mill" || damage?.Op != "OP_DealDamage" || m is null || d is null
			|| m.Value( mill, "Count" ).Trim() is not { Length: > 0 } type || d.Value( damage, "Amount" ) != "that many" || d.Value( damage, "True" ) == "true" )
			return "";
		var who = m.Value( mill, "Who" );
		var hit = d.Value( damage, "Who" );
		var taker = hit == who ? (who is Who.You or "" or null ? "you take" : "they take") : $"{Subject( hit )} {Verb( hit, "take" )}";
		var each = $"{d.Value( damage, "Per" )} {Mastery( d.Value( damage, "Mastery" ) )}damage";
		var amount = m.Value( mill, "Amount" );
		var head = $"{Subject( who )} {Verb( who, "mill" )} {amount}";
		var article = "AEIOU".Contains( char.ToUpperInvariant( type[0] ) ) ? "an" : "a";
		return amount == "1"
			? $"{head}, and if it is {article} {type} type card, {taker} {each}"
			: $"{head}, then {taker} {each} for each {type} type card milled this way";
	}

	static string Count( string count, string noun ) => count == "1" ? $"1 {noun}" : $"{count} {noun}s";

	/// <summary>A Mastery word followed by a space, or nothing for none. Light is stored as "Sun".</summary>
	static string Mastery( string mastery ) => string.IsNullOrWhiteSpace( mastery ) ? "" : (mastery == "Sun" ? "Light" : mastery) + " ";

	/// <summary>Plurals after counts above 1 ("discard 2 other card" reads "cards"), single spaces, no blank ends.</summary>
	public static string Tidy( string text )
	{
		// A count is a number not right after another number: in "1 500 Shield" the 500 is the Shield's size, not a count.
		text = Regex.Replace( text ?? "", @"(?<!\d |\bone )\b(\d*[02-9]|\d{2,}|that many) (card|round|Mend|Trap|Shield|Blade|Mantle|Material)\b(?!s)", "$1 $2s" );
		text = Regex.Replace( text, @"(?<!\d )\b1 (card|round|Mend|Trap|Shield|Blade|Mantle|Material)s\b", "1 $1" );
		// A blank card name prints nothing, not empty quotes ("select and draw 1 Ice card").
		text = text.Replace( " \"\"", "" );
		// 'A|B' name lists read '"A" or "B"'.
		while ( Regex.IsMatch( text, "\"([^\"|]+)\\|([^\"]+)\"" ) )
			text = Regex.Replace( text, "\"([^\"|]+)\\|([^\"]+)\"", "\"$1\" or \"$2\"" );
		// Mastery lists "Fire/Life" read "Fire or Life".
		text = Regex.Replace( text, @"\b(Ice|Fire|Storm|Myth|Life|Death|Balance|Shadow|Embraced|Spectre|Crimson|Light|Darkness)/(?=[A-Z])", "$1 or " );
		while ( Regex.IsMatch( text, @"\b(\w+) or (\w+) or " ) )
			text = Regex.Replace( text, @"\b(\w+) or (\w+) or ", "$1, $2 or " );
		// A Card Type before a card reads "Damage type" ('Evade Cast 1 Damage type "Kitharas" card').
		text = Regex.Replace( text, @"\bDamage (?=(""[^""]+"" )?cards?\b)", "Damage type " );
		// House words (Niduus, 2026-11-19): Select and Draw, Light Mana, HP.
		text = Regex.Replace( text, @"\b[Ss]elect and [Dd]raw\b", "Select and Draw" );
		text = Regex.Replace( text, @"\b(Light|Darkness|LIGHT|DARKNESS) mana\b", m => Title( m.Groups[1].Value ) + " Mana" );
		text = Regex.Replace( text, @"\b[Hh]ealth\b(?! cost)", "HP" );
		text = Regex.Replace( text, @" on you(?=[.,;:)]|$)", " on yourself" );
		text = text.Replace( "gains Any Mana", "gains Mana" );
		// A count straight before a value is a word: "Gain three 300 Blades", "give one 400 Trap" (Niduus, 2026-11-19).
		text = Regex.Replace( text, @"(?<![\d.%] |\d)\b([1-9]|1[0-2]) (?=[-?]?\d|-?\?|-?X\b)", m => Words[int.Parse( m.Groups[1].Value )] + " " );
		text = Regex.Replace( text, @"\s{2,}", " " ).Trim();
		// Plural across a card's describing words: 'Select and Draw 2 "Kitharas" cards'.
		text = Regex.Replace( text, @"(?<![\d] )\b(\d*[02-9]|\d{2,}|two|three|four|five|six|seven|eight|nine|ten) ((?:(?!(?:per|of|in|from|with|on|to|and|or|if)\b)[\w""-]+ ){1,3})card\b(?!s)", "$1 $2cards" );
		return text;
	}

	static readonly string[] Words = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };

	static string Title( string word ) => word.Length == 0 ? word : char.ToUpperInvariant( word[0] ) + word[1..].ToLowerInvariant();

	/// <summary>Upper-cases the first letter, leaving the rest as written.</summary>
	public static string Capitalize( string text ) =>
		string.IsNullOrEmpty( text ) ? text : char.ToUpper( text[0], CultureInfo.InvariantCulture ) + text[1..];

	/// <summary>Plain verbs that drop to lower case after a connector ("Then give", "Also you gain"); mechanic names keep theirs ("Then Stun", "Then Void").</summary>
	static readonly HashSet<string> PlainVerbs = new( StringComparer.Ordinal )
	{
		"Give", "You", "It", "Deal", "Draw", "Discard", "Destroy", "Pay", "Gain", "Heal", "Send", "Send", "Return", "Add", "Attach",
		"Select", "Steal", "Convert", "Detonate", "Reveal", "Target", "Halve", "Call", "Choose", "Negate", "Reflect", "They", "Take",
		// "...; if the revealed card is a "Havoc" card, each enemy draws ..." (Grandmaster of the Abyssal Seal, wording audit).
		"Each",
		// "..., then the next Damage type card you Cast this turn costs 2 less Light Mana" (Thrifty Ritual, game v0.8.219).
		"The",
	};

	/// <summary>Lower-cases a plain verb that continues a sentence ("Then you gain", "Also give").</summary>
	public static string Continue( string text )
	{
		if ( string.IsNullOrEmpty( text ) )
			return text;
		if ( text.StartsWith( "Select and Draw", StringComparison.Ordinal ) )
			return text;
		// "..., then for the rest of this turn, ..." (Overture of Souls, game v0.8.169).
		if ( text.StartsWith( "For the rest of ", StringComparison.Ordinal ) )
			return "f" + text[1..];
		var first = text.Split( ' ', 2 )[0];
		return PlainVerbs.Contains( first ) ? char.ToLower( text[0], CultureInfo.InvariantCulture ) + text[1..] : text;
	}

	/// <summary>"an" before a vowel sound ("an Ice card"), else "a".</summary>
	static string Article( string word ) => word.Length > 0 && "AEIOU".Contains( char.ToUpperInvariant( word[0] ) ) ? "an" : "a";
}
