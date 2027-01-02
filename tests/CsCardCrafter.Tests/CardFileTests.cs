// Copyright (c) 2026 Niduus. All rights reserved.
using ChaosSpells.Cards;
using CsCardCrafter.Core.Cards;
using CsCardCrafter.Core.Checks;
using Xunit;

namespace CsCardCrafter.Tests;

public class CardFileTests
{
	static readonly GameFolder Game = GameFolder.Find() ?? throw new InvalidOperationException( "The chaos_spells_sbox submodule is missing: git submodule update --init" );

	[Fact]
	public void FindsTheGameAndAllItsCards()
	{
		var broken = new List<string>();
		var cards = Game.LoadCards( broken );
		Assert.Empty( broken );
		Assert.True( cards.Count >= 392, $"only {cards.Count} cards" );
	}

	/// <summary>
	/// Opening and saving a game card without edits gives back the same file, so the crafter never rewrites cards it
	/// didn't change. The allowed differences: older cards have no DuoMasteries or IsTutorial line, which saving adds empty.
	/// </summary>
	[Fact]
	public void GameCardsRoundTripUnchanged()
	{
		static string Plain( string json ) => json.Replace( "\r\n", "\n" ).Replace( "  \"DuoMasteries\": [],\n", "" ).Replace( "  \"IsTutorial\": false,\n", "" ).TrimEnd() + "\n";
		var changed = Game.LoadCards()
			.Where( c => Plain( CardFile.Write( c.Card ) ) != Plain( File.ReadAllText( c.Path ) ) )
			.Select( c => Path.GetFileName( c.Path ) )
			.ToList();
		Assert.True( changed.Count == 0, "Changed on save: " + string.Join( ", ", changed.Take( 10 ) ) );
	}

	/// <summary>
	/// Every playable game card is built the way the crafter builds cards: blocks the game knows in its slots, and an
	/// Option effect for each "Choose one" option, so opening any of them in the crafter shows how it works.
	/// </summary>
	[Fact]
	public void GameCardsAreBuiltFromBlocks()
	{
		var playable = Game.LoadCards().Select( c => c.Card ).Where( c => c.IsPlayable && !c.IsToken ).ToList();
		var unbuilt = playable.Where( c => !c.Effects.Any( e => e.HasOperations ) && c.Effects.Any( e => e.Section is not (EffectSection.Combat or EffectSection.Flavor) ) ).Select( c => c.Name ).ToList();
		Assert.True( unbuilt.Count == 0, "No blocks: " + string.Join( ", ", unbuilt ) );
		var problems = playable.SelectMany( c => CardChecks.Run( c ).Where( r => r.Level == CheckLevel.Problem && (r.Message.Contains( "no block" ) || r.Message.Contains( "Option effect" )) ).Select( r => $"{c.Name}: {r.Message}" ) ).ToList();
		Assert.True( problems.Count == 0, string.Join( "; ", problems.Take( 10 ) ) );
	}

	/// <summary>
	/// Siaenar (Niduus's rework, 2026-12-04, game v0.8.250): every effect's blocks write its own typed words, and the new
	/// blocks are offered to any card.
	/// </summary>
	[Fact]
	public void SiaenarsNewBlocksWriteItsText()
	{
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		var si = cards.First( c => c.Name == "Siaenar, Protector of Spawns" );
		foreach ( var effect in si.Effects.Where( e => e.HasOperations && e.Section != EffectSection.Combat ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( si, effect ) );
		Assert.Equal( "You can Fusion Cast this card from your hand, using 2 other cards from your hand as materials.", si.Effects[0].Text );
		Assert.Contains( "or 2 if the detached card is a \"Spawn\" card", si.Effects[1].Text );
		Assert.Equal( "While this card is on the Battlefield, during the End Stage of your turn: Detach 1 from this card.", si.Effects[2].Text );
		var combat = si.Effects.First( e => e.Section == EffectSection.Combat ).Always[0];
		Assert.Equal( "+75 per card in every Abyss", CsCardCrafter.Core.Text.OracleText.Of( combat ) );
		Assert.False( ChaosSpells.Rules.Blocks.FusionCastSelfBlock.IsExclusive( si ) );
		foreach ( var id in new[] { "OP_RevealListingFusion", "OP_DetachFromThis" } )
			Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( id ) );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_SelectAndDrawListedMaterial" ).Params, p => p.Key == "MoreIfDetached" );
	}

	/// <summary>
	/// The Love of Two Knights (Niduus's rework, 2026-12-04, game v0.8.251): 1 card of each name, "they gain", "if you
	/// control" both names, and the Anchored heal joined to the Anchored part with a comma.
	/// </summary>
	[Fact]
	public void LoveOfTwoKnightsReworkWritesItsText()
	{
		var love = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "The Love of Two Knights" );
		var field = love.Effects.First( e => e.Section == EffectSection.Field );
		var abyss = love.Effects.First( e => e.Section == EffectSection.Abyss );
		Assert.Equal( "Evade Cast 1 Select non-Fusion Damage type \"Yharim\" card and 1 non-Fusion Damage type \"Nyxara\" card from your hand or Main Deck, then they gain Anchored 6 Rounds, and each time one of them is destroyed or tributed while it has that Anchored, Heal 1400.", CsCardCrafter.Core.Text.EffectWriter.Write( love, field ) );
		Assert.StartsWith( "While this card is in your Abyss, if you control \"Nyxara the Maledictus\" and \"Yharim the Fallen\", you can Void this card:", CsCardCrafter.Core.Text.EffectWriter.Write( love, abyss ) );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_HealIfLostWhileAnchored" ) );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_EvadeCastFrom" ).Params, p => p.Key == "OneEach" );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_CardGainsKeyword" ).Params, p => p.Key == "AllCast" );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_IfHaveCard" ).Params, p => p.Key == "All" );
	}

	/// <summary>
	/// Phantasmal Beast - Ariseheart (Niduus's rework, 2026-12-04, game v0.8.252): every effect the crafter writes reads
	/// exactly as the card prints it, and the new blocks and settings are there for any card.
	/// </summary>
	[Fact]
	public void AriseheartReworkWritesItsText()
	{
		var beast = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Phantasmal Beast - Ariseheart" );
		Assert.False( beast.IsDev );
		foreach ( var effect in beast.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( beast, effect ) );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_SendAllOtherCards" ) );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_NegateAttachments" ) );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_AbsorbSentCards" ).Params, p => p.Key == "Decks" );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_FusionCastSelf" ).Params, p => p.Key == "OrRarity" );
	}

	/// <summary>
	/// Kitharas Was Silenced (Niduus's design, 2026-11-20): an Aura's activated effect says it works from the Aura, and the
	/// Evade Cast and "gains a keyword" blocks write the card's own words, word for word.
	/// </summary>
	[Fact]
	public void KitharasWasSilencedWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Kitharas Was Silenced" );
		foreach ( var effect in card.Effects.Where( e => e.Section is EffectSection.Field or EffectSection.Abyss or EffectSection.Keyword ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( "While this card is your Aura, you can Evade Cast 1 Select non-Fusion Damage type \"Kitharas\" card from your hand, then it gains Final Will.",
			CsCardCrafter.Core.Text.EffectWriter.Write( card, card.Effects.First( e => e.Section == EffectSection.Field ) ) );
		Assert.Equal( "While this card is in your Abyss, you can Void this card: Evade Cast 1 target non-Fusion \"Kitharas\" card with a listed cost of 7 Light Mana from your Abyss, then it gains Anchored 3 Rounds.",
			CsCardCrafter.Core.Text.EffectWriter.Write( card, card.Effects.First( e => e.Section == EffectSection.Abyss ) ) );
		// The once-per limit is the end note (Niduus, 2026-11-21).
		Assert.Equal( "You can only activate this card's Aura and Abyss effects once per turn.", CsCardCrafter.Core.Text.EffectWriter.UsageLine( card ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card ) );
	}

	/// <summary>
	/// Carnage (Niduus's design, 2026-11-27): "While this card is your Aura", "in your Abyss", the hand-to-Abyss trade with
	/// "and if you do", the "hand or Deck" Evade Cast, and a once per Conflict end note shared by name.
	/// </summary>
	[Fact]
	public void CarnageWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Carnage" );
		foreach ( var effect in card.Effects )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( "You can only activate \"Carnage\"'s Aura and Abyss effects once per turn.", CsCardCrafter.Core.Text.EffectWriter.UsageLine( card ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card ) );
	}

	/// <summary>
	/// The All-Inspiring Nyxara (Niduus's design, 2026-11-27): Fusion materials of each name from the hand or field, the
	/// "when an enemy targets you" response with its detach from another Fusion, a Combat of two damage types, and the
	/// Abyss effect's "another" condition and shuffle cost; the end note mixes once per turn and once per Conflict.
	/// </summary>
	[Fact]
	public void AllInspiringNyxaraWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "The All-Inspiring Nyxara" );
		foreach ( var effect in card.Effects )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card ) );
	}

	/// <summary>
	/// Yharim the Inspired Defender (Niduus's design, 2026-11-28): one Fusion material of either name, a detach that Evade
	/// Casts a Fusion card from hand or Side Deck, Anchored while named cards are out, a Combat bonus naming two names
	/// (counted once) with Shields to target ally, and the Abyss return of up to 2 targets to their own Decks.
	/// </summary>
	[Fact]
	public void YharimTheInspiredDefenderWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Yharim the Inspired Defender" );
		foreach ( var effect in card.Effects )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card ) );
	}

	/// <summary>
	/// Yharon the Hatchling (Niduus 2026-11-28): the Abyss effect answers "when an enemy takes True Damage" from the Abyss
	/// and reads "While this card is in your Abyss, when an enemy takes True Damage, you can return this card to your hand".
	/// </summary>
	[Fact]
	public void YharonTheHatchlingWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Yharon the Hatchling" );
		var abyss = card.Effects.First( e => e.Section == ChaosSpells.Cards.EffectSection.Abyss );
		Assert.Equal( "While this card is in your Abyss, when an enemy takes True Damage, you can return this card to your hand.", abyss.Text );
		Assert.Equal( abyss.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, abyss ) );
	}

	/// <summary>
	/// Deal with Death, A Pact with Sin and Umbra, the Ruler of Rulers (Niduus's designs, 2026-11-28): "then in 3 rounds,
	/// ..." delayed effects, doubling mana, a True Damage X, the opponent-picked Fusion Cast, the Select-a-field-card
	/// bounce whose gain can't be doubled, a Select and Draw with a fallback and a self-including legal Evade Cast.
	/// </summary>
	[Theory]
	[InlineData( "Deal with Death" )]
	[InlineData( "A Pact with Sin" )]
	[InlineData( "Umbra, the Ruler of Rulers" )]
	public void NewCardsOfNovember28WriteTheirText( string name )
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == name );
		foreach ( var effect in card.Effects.Where( e => e.Section != EffectSection.Option && e.HasOperations && e.Section != EffectSection.Keyword ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
	}

	/// <summary>
	/// Ymir the Unsanctioned Ruler, the first Darkness Enhanced card (Niduus, 2026-11-28): a Hand effect that reveals the
	/// card and shuffles it into the Side Deck before a Select and Draw that may take it back, a Mastery-only Shield
	/// bonus, and a Combat Select and Draw that Voids the card when there is nothing to draw.
	/// </summary>
	[Fact]
	public void YmirWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Ymir the Unsanctioned Ruler" );
		foreach ( var effect in card.Effects.Where( e => e.Section != EffectSection.Option && e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
		Assert.True( card.IsDarknessEnhanced );
		Assert.Equal( ChaosSpells.Cards.DeckKind.Side, card.BuildsInto );
		// Filed with its Mastery and numbered like a regular card, not as a Fusion.
		Assert.Equal( "Ice", CsCardCrafter.Core.Cards.GameFolder.CollectionFor( card ) );
		Assert.True( CsCardCrafter.Core.Cards.GameFolder.NextId( card, new[] { card } ) < 1000 );
		// The crafter keeps a Darkness Enhanced card in the Side Deck whatever its Deck field said.
		card.Deck = ChaosSpells.Cards.DeckKind.Main;
		CsCardCrafter.Core.Cards.CardParts.ApplyLook( card );
		Assert.Equal( ChaosSpells.Cards.DeckKind.Side, card.Deck );
		Assert.Equal( CsCardCrafter.Core.Cards.CardParts.SideDeckIcon, card.DeckIcon );
	}

	/// <summary>
	/// The Darkness Enhanced set (Niduus approved 2026-11-30): one card for each other Mastery, each written by the
	/// crafter exactly as printed.
	/// </summary>
	[Fact]
	public void DarknessEnhancedSetWritesItsText()
	{
		var names = new[] { "Raijin the Unchained Tempest", "Sphinx of the Unspoken Riddle", "Yggdrasil the Withering Root", "Charon the Unpaid Ferryman",
			"Banshee of the Endless Wail", "Strigoi the Blood-Starved", "Anubis the Unweighed Heart", "Erebus the Lightless Veil", "Seraph of the Eclipsed Sun" };
		var cards = Game.LoadCards().Select( c => c.Card ).Where( c => names.Contains( c.Name ) ).ToList();
		Assert.Equal( names.Length, cards.Count );
		var wrong = new List<string>();
		foreach ( var card in cards )
		{
			Assert.True( card.IsDarknessEnhanced, card.Name );
			foreach ( var effect in card.Effects.Where( e => e.Section != EffectSection.Option && e.HasOperations ) )
				if ( CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) is var written && written != effect.Text )
					wrong.Add( $"{card.Name}\n  printed: {effect.Text}\n  written: {written}" );
			var description = CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false );
			if ( description != card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ) )
				wrong.Add( $"{card.Name}\n  description: {description}" );
		}
		Assert.True( wrong.Count == 0, string.Join( "\n", wrong ) );
	}

	/// <summary>
	/// Djinn of all Crazed (Niduus's design, 2026-11-29, game v0.8.138): the second Darkness Enhanced card, with the
	/// "next Combat also gives Traps" block, a Damage Overtime Combat and an Abyss draw of a Life card that mentions
	/// "Overtime". Ymir became Limit 2 with No Reshuffle.
	/// </summary>
	[Fact]
	public void DjinnWritesItsText()
	{
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		var card = cards.First( c => c.Name == "Djinn of all Crazed" );
		foreach ( var effect in card.Effects.Where( e => e.Section != EffectSection.Option && e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
		Assert.True( card.IsDarknessEnhanced );
		Assert.Equal( "Fire", CsCardCrafter.Core.Cards.GameFolder.CollectionFor( card ) );
		var ymir = cards.First( c => c.Name == "Ymir the Unsanctioned Ruler" );
		Assert.Equal( 2, ymir.MaxCopies );
		Assert.Contains( "noreshuffle", ymir.ReshuffleIcon );
		// The usage count typed in the keyword line is what the game plays by.
		var typed = CsCardCrafter.Core.Cards.CardFile.Copy( card );
		typed.KeywordParams.Clear();
		CsCardCrafter.Core.Text.KeywordLine.ReadUsages( typed );
		Assert.Equal( "2", typed.KeywordParams["sanctifiedUsages"] );
		typed.Description = typed.Description.Replace( "Sanctified 2", "Sanctified 1" );
		CsCardCrafter.Core.Text.KeywordLine.ReadUsages( typed );
		Assert.False( typed.KeywordParams.ContainsKey( "sanctifiedUsages" ) );
	}

	/// <summary>
	/// Taziiteth the Heavenly Dragon (Niduus's design, 2026-11-28, game v0.8.115): the Elude that says what it eludes, a
	/// Field answer to another player targeting you or your cards, the Final Will step-up, the Masterless lock and the
	/// Abyss cost that Voids the whole Abyss.
	/// </summary>
	[Fact]
	public void TaziitethWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Taziiteth the Heavenly Dragon" );
		foreach ( var effect in card.Effects.Where( e => e.Section != EffectSection.Option && e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
		Assert.Contains( "While this card is on the field, when another player's Cast or activation targets you, a card you control, or a card in your Hand, Abyss or Void, you can Void 1 Select card from your hand: Negate that Cast or activation, and if you do, this card gains Final Will, or Void this card if it already has Final Will.", card.Description );
		Assert.Contains( "eluding half its Light Mana cost (you still pay the other half, rounded up)", card.Description );
		Assert.Equal( "Masterless", CsCardCrafter.Core.Cards.GameFolder.CollectionFor( card ) );
	}

	/// <summary>
	/// World's End (Niduus's Domain, 2026-11-28, game v0.8.116): one "While this card is on the field" statement for the
	/// field card limit, the Void-down and the granted tribute, after its Final Will keyword line.
	/// </summary>
	/// <summary>
	/// "Evade Cast ... (treated as a Fusion Cast)" (Niduus 2026-12-03, game v0.8.241): every card that Fusion Casts has the
	/// Evade switch on, its typed text matches, and the switch is a blank the crafter shows on every Fusion Cast block.
	/// </summary>
	[Fact]
	public void FusionCastersEvadeCastTreatedAsFusionCast()
	{
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		foreach ( var name in new[] { "Kitharas Hexation", "Icesheet Fusion", "Gaze of the Thousand Eyed", "Kitharas Fusion Motion",
			"Screeching Cries from the Other Dimension", "Crimes Against Kitharas", "Umbra, the Ruler of Rulers" } )
		{
			var card = cards.First( c => c.Name == name );
			var ops = card.Effects.SelectMany( e => e.Then ).Where( o => o.Op.StartsWith( "OP_FusionCast" ) && o.Op != "OP_FusionCastOnlyBy" ).ToList();
			Assert.NotEmpty( ops );
			Assert.All( ops, o => Assert.True( ChaosSpells.Rules.Blocks.EvadeFusion.On( o ), $"{name}: {o.Op} has Evade on" ) );
			Assert.Contains( "(treated as a Fusion Cast)", card.Description );
		}
		foreach ( var id in new[] { "OP_FusionCastSelf", "OP_FusionCastRecipe", "OP_FusionCastNamed", "OP_FusionCastNamedUsing", "OP_FusionCastUsingSelf", "OP_FusionCastOther", "OP_FusionCastUsingCast", "OP_FusionCastOpponentPicks" } )
			Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( id ).Params, p => p.Key == ChaosSpells.Rules.Blocks.EvadeFusion.Param );
		var hex = new OperationBlock { Op = "OP_FusionCastNamed", Params = { ["Materials"] = "Duo-Mastery", ["Evade"] = "true" } };
		Assert.StartsWith( "Evade Cast 1 \"Kitharas\" Fusion card from your hand or Side Deck (treated as a Fusion Cast). Materials:", CsCardCrafter.Core.Text.OracleText.Of( hex ) );
	}

	/// <summary>
	/// Screeching Cries from the Other Dimension (Niduus 2026-12-03, game v0.8.210): its blocks write its approved words,
	/// and Siaenar's Fusion Cast block still writes its own with the blanks left alone.
	/// </summary>
	[Fact]
	public void ScreechingCriesWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Screeching Cries from the Other Dimension" );
		string W( int i ) => CsCardCrafter.Core.Text.EffectWriter.Write( card, card.Effects[i] );
		// Game v0.8.408 (Niduus 2026-12-24, "a staple for Fusion decks"): Unbound, the toll spares a player who controls a
		// Fusion card, the search is free, and the Fusion Cast costs 5 Light Mana.
		Assert.Equal( "Unbound.", W( 0 ) );
		Assert.Equal( card.Effects[1].Text, W( 1 ) );
		Assert.EndsWith( "did not Fusion Cast a card this turn and controls no Fusion card, they take 200 True Damage.", W( 1 ) );
		Assert.Equal( "While this card is on the field, you can Select and Draw 1 Fusion card from your Side Deck; you can not Cast it this turn, and cards you control with its name have their effects negated for the rest of this turn.", W( 2 ) );
		Assert.Contains( "pay 5 Light Mana: Reveal 1 Fusion card in your Side Deck and Evade Cast it (treated as a Fusion Cast), Voiding its Fusion Materials from your hand, Deck, Abyss and/or any field instead of attaching them", W( 3 ) );
		Assert.Contains( "it gains Anchored 3 Rounds", W( 3 ) );
		var siaenar = new OperationBlock { Op = "OP_FusionCastOther" };
		Assert.Equal( "Fusion Cast 1 non-Exclusive Fusion Cast card from your hand or Side Deck, using cards in your hand as materials", CsCardCrafter.Core.Text.OracleText.Of( siaenar ) );
	}

	[Fact]
	public void KitharasFusionMotionWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Kitharas Fusion Motion" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
		Assert.StartsWith( "While this card is in your hand, you can reveal it and 1 Fusion card in your hand:", card.Effects[0].Text );
		Assert.Contains( "and its Hand effect once per turn", card.Description );
		// The toll is general: 10% + 5% per attachment.
		var toll = new OperationBlock { Op = "OP_CostTargetFusionPayPerAttached", Params = { ["Base"] = "10", ["Each"] = "5" } };
		Assert.Equal( "pay X% of your HP (X = 10 + 5 per card attached to that Fusion card)", CsCardCrafter.Core.Text.OracleText.Of( toll ) );
	}

	/// <summary>Quick Casts are Unbound unless Bound; Selfish World is Bound for the Conflict (game v0.8.249, Niduus 2026-12-04).</summary>
	[Fact]
	public void QuickCastsUnboundSelfishWorldBoundForConflict()
	{
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		foreach ( var qc in cards.Where( c => c.IsQuickCast && ChaosSpells.Rules.Blocks.BoundBlock.Of( c ) is null ) )
		{
			Assert.StartsWith( "{BEG}Unbound", qc.Description );
			Assert.StartsWith( "{BEG}Unbound.{END}", CsCardCrafter.Core.Text.CardWriter.Description( qc, keepTyped: false ) );
		}
		var sw = cards.First( c => c.Name == "Selfish World: Elements" );
		Assert.True( ChaosSpells.Rules.Blocks.BoundBlock.ConflictLong( sw ) );
		Assert.Equal( "Bound for the Conflict: Ice, Fire, Storm", CsCardCrafter.Core.Text.KeywordLine.Phrase( sw, "Bound" ) );
		Assert.Equal( "Bound: Kitharas", CsCardCrafter.Core.Text.KeywordLine.Phrase( cards.First( c => c.Name == "Crimes Against Kitharas" ), "Bound" ) );
		var parts = CsCardCrafter.Core.Text.KeywordLine.Parts( "Bound for the Conflict: Ice, Fire, Storm." );
		Assert.NotNull( parts );
		Assert.Single( parts );
		Assert.StartsWith( "{BEG}Bound for the Conflict: Ice, Fire, Storm.{END}", CsCardCrafter.Core.Text.CardWriter.Description( sw, keepTyped: false ) );
		foreach ( var name in new[] { "Fast Hands" } )
		{
			var card = cards.First( c => c.Name == name );
			Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ).Replace( "}\n{", "}{" ) );
		}
	}

	/// <summary>Not Today, Satan! (Niduus 2026-12-03): Unbound, Reflect at target enemy, players take turns.</summary>
	[Fact]
	public void NotTodaySatanWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Not Today, Satan!" );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
		Assert.StartsWith( "{BEG}Unbound.{END}", card.Description );
		Assert.Contains( "Reflect that Combat at target enemy", card.Description );
		Assert.Contains( "You can only activate 1 \"Not Today, Satan!\" per response, and never in answer to your own.", card.Description );
		// The blocks are general: any name, and a Reflect that goes back at its sender.
		var limit = new OperationBlock { Op = "OP_AnswerPerResponse", Params = { ["Name"] = "Mirror" } };
		Assert.Equal( "You can only activate 1 \"Mirror\" per response, and never in answer to your own", CsCardCrafter.Core.Text.OracleText.Of( limit ) );
		Assert.Equal( "Reflect that Combat (each later Reflect in that Combat adds 20% to all Reflected damage)", CsCardCrafter.Core.Text.OracleText.Of( new OperationBlock { Op = "OP_ReflectCombatDamage", Params = { ["Bonus"] = "20" } } ) );
		Assert.True( ChaosSpells.Cards.CardKeywords.Glossary.ContainsKey( "Unbound" ) );
	}

	/// <summary>Infernity in Emptiness (Niduus 2026-12-03): reveal-until loop, Anti-Search, Bedrock, Void ward.</summary>
	[Fact]
	public void InfernityInEmptinessWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Infernity in Emptiness" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
		// The loop is general: any type, misses to the Abyss, the found card to the hand.
		var loop = new OperationBlock { Op = "OP_RevealTopUntil", Params = { ["Deck"] = "Side Deck", ["Type"] = "Cast", ["Miss"] = "Abyss", ["Found"] = "Hand", ["Max"] = "0" } };
		Assert.Equal( "Reveal the top card of your Side Deck: if it is not a Cast type card, send it to the Abyss, then repeat this until a Cast type card is revealed, and add that card to your hand", CsCardCrafter.Core.Text.OracleText.Of( loop ) );
	}

	[Fact]
	public void WorldsEndWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "@ World's End" );
		foreach ( var effect in card.Effects.Where( e => e.Section != EffectSection.Option && e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
		Assert.Contains( "While this card is on the field, every player can only control 1 card (Attachments count, Domains do not), every player Voids Select cards they control until only 1 remains, and every player can tribute the card they control.", card.Description );
		Assert.Equal( "Shadow", CsCardCrafter.Core.Cards.GameFolder.CollectionFor( card ) );
		// The block is general: 2 cards, and no granted tribute.
		var op = new OperationBlock { Op = "OP_FieldCardLimit", Params = { ["Count"] = "2", ["Tribute"] = "false" } };
		Assert.Equal( "While this card is on the field, every player can only control 2 cards (Attachments count, Domains do not), and every player Voids Select cards they control until only 2 remain", CsCardCrafter.Core.Text.OracleText.Of( op ) );
	}

	/// <summary>
	/// Mythic Sequester (Niduus 2026-11-28): Immunity is a Gain keyword, so a player gains it in the effect ("; you gain
	/// Immunity 3") and it never goes in a keyword line, even when a card lists it as a keyword.
	/// </summary>
	[Fact]
	public void ImmunityIsAGainKeyword()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Mythic Sequester" );
		var combat = card.Effects.Single( e => e.Section == EffectSection.Combat );
		Assert.Equal( "Combat: 1200 Myth damage to target enemy and Stun them for 1 round; you gain Immunity 3.", CsCardCrafter.Core.Text.EffectWriter.Write( card, combat ) );
		Assert.Equal( combat.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, combat ) );
		Assert.DoesNotContain( "{BEG}Immunity", card.Description );
		Assert.True( CsCardCrafter.Core.Text.KeywordLine.IsGainKeyword( "Immunity" ) );
		card.Keywords.Add( "Immunity" );
		Assert.DoesNotContain( "{BEG}Immunity", CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
	}

	/// <summary>
	/// Quotes go at the very top of the card (Niduus 2026-11-30, as on Yharim the Fallen): the writer puts a Flavor
	/// effect first whatever its place in the list, in italics.
	/// </summary>
	[Fact]
	public void QuoteGoesAtTheTop()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "@ World's End" );
		Assert.StartsWith( "{BEG}<i>\"This is where everything goes to die\"</i>{END}{BEG}Final Will.{END}", CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
		var flavor = card.Effects.First( e => e.Section == EffectSection.Flavor );
		card.Effects.Remove( flavor );
		card.Effects.Add( new CardEffect { Section = EffectSection.Flavor, Text = "\"Plain quote\"" } );
		Assert.StartsWith( "{BEG}<i>\"Plain quote\"</i>{END}", CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ) );
	}

	/// <summary>
	/// In Desperate Need (Niduus's Spirit, 2026-11-28): the whole hand back to the Deck with a shuffle, a Select and
	/// Draw from either deck picked after that, revealing it, and X% of max HP from the drawn card's highest cost.
	/// </summary>
	[Fact]
	public void InDesperateNeedWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "In Desperate Need" );
		var effect = card.Effects.Single();
		Assert.Equal( "Return all cards in your hand to your Deck and shuffle it, then Select and Draw 1 card from your Deck and reveal it, also take X% of your max HP as True Damage (X = the highest cost on that card; if it has no cost, X = 7).",
			CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
	}

	/// <summary>
	/// Emergency Landing (Niduus's design, 2026-11-27): the "your HP is 33% or less" innate condition, the legal Evade
	/// Cast from several places, Frontline with Final Will in one breath, and the Conflict-long "Dragon" lock.
	/// </summary>
	[Fact]
	public void EmergencyLandingWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Emergency Landing" );
		foreach ( var effect in card.Effects )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card ) );
	}

	/// <summary>
	/// Spawn hand effect (Niduus approved, 2026-11-23): an "if this card is in your hand" condition on a Hand effect you
	/// activate leads as "While this card is in your hand", and the once per Conflict limit is the end note.
	/// </summary>
	[Theory]
	[InlineData( "Spawn of Ice", "Ice" )]
	[InlineData( "Spawn of Spectre", "Spectre" )]
	[InlineData( "Spawn of Death", "Death" )]
	[InlineData( "Spawn of Light", "Light" )]
	public void SpawnHandEffectWritesItsText( string name, string mastery )
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == name );
		var hand = card.Effects.First( e => e.Section == EffectSection.Hand );
		// Game v0.8.149: it also locks you into its Mastery for the rest of the turn.
		Assert.Equal( $"While this card is in your hand, you can pay 3 Light Mana and discard this card: Select and Draw 1 {mastery} card from your Main Deck, then you gain Bound: {mastery}.",
			CsCardCrafter.Core.Text.EffectWriter.Write( card, hand ) );
		Assert.Equal( hand.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, hand ) );
		Assert.Equal( "You can only activate this card's Hand effect once per Conflict.", CsCardCrafter.Core.Text.EffectWriter.UsageLine( card ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card ) );
		// The name-wide limit and the once-per end note print as one sentence (Niduus, 2026-11-28).
		Assert.EndsWith( "{BEG}You can only activate 1 \"Spawn\" card per round, and this card's Hand effect once per Conflict.{END}",
			CsCardCrafter.Core.Text.CardWriter.Description( card ) );
	}

	/// <summary>
	/// The Kitharas combo redesign (Niduus approved, 2026-11-22): every effect of the rebuilt cards writes the approved
	/// words from its blocks, and the once-per end note names Battlefield effects.
	/// </summary>
	[Theory]
	[InlineData( "Kitharas Mordiael", "You can only activate this card's Hand and tributed effects once per turn." )]
	[InlineData( "Kitharas Tribute", "You can only activate this card and its Abyss effect once per turn." )]
	[InlineData( "Kitharas Sentence", "You can only activate this card once per turn." )]
	[InlineData( "Kitharas Hexation", "You can only activate this card once per turn." )]
	[InlineData( "Kitharas Devourer", "You can only activate this card's Battlefield effect once per turn." )]
	[InlineData( "Kitharas Andromeda", "You can only activate this card's Hand and Battlefield effects once per turn." )]
	[InlineData( "Kitharas Consumer", "" )]
	[InlineData( "Lumeria of Kitharas", "You can only activate this card's Abyss effect once per turn." )]
	[InlineData( "Crimes Against Kitharas", "You can only activate this card once per turn." )]
	public void KitharasRedesignWritesItsText( string name, string usage )
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == name );
		// Hand, Abyss and Persistent effects keep their live wording ("You can Void this card from your Abyss: ..."), typed by hand.
		foreach ( var effect in card.Effects.Where( e => e.HasOperations && e.Section is not (EffectSection.Keyword or EffectSection.Hand or EffectSection.Abyss or EffectSection.Persistent) ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( usage, CsCardCrafter.Core.Text.EffectWriter.UsageLine( card ) );
	}

	/// <summary>
	/// Fast Hands (once per turn, game v0.8.100) and its mana twin Overdose (game v0.8.106, Niduus 2026-11-28) write
	/// their printed text from their blocks: the Quick Cast's own cost isn't printed, and Overdose's optional Enhance
	/// reads as an activation cost ("you can Enhance this card for 1 Darkness Mana: ...").
	/// </summary>
	[Theory]
	[InlineData( "Fast Hands" )]
	[InlineData( "Overdose" )]
	public void QuickCastMirrorsWriteTheirText( string name )
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == name );
		Assert.Equal( card.Description.Replace( "\n", "" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
	}

	/// <summary>An option's Option effect never prints as a line of its own, and two effects sharing one text print it once.</summary>
	[Fact]
	public void OptionsAndSharedTextPrintOnce()
	{
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		var headstart = cards.First( c => c.Name == "Headstart" );
		var text = CsCardCrafter.Core.Text.CardWriter.Description( headstart );
		Assert.Equal( 1, System.Text.RegularExpressions.Regex.Matches( text, "draw 1 card now" ).Count );
		var paired = cards.First( c => c.Effects.GroupBy( e => e.Text ).Any( g => g.Count() == 2 && g.Key.Length > 0 ) );
		var shared = paired.Effects.GroupBy( e => e.Text ).First( g => g.Count() == 2 && g.Key.Length > 0 ).Key.Trim();
		Assert.Equal( 1, System.Text.RegularExpressions.Regex.Matches( CsCardCrafter.Core.Text.CardWriter.Description( paired ), System.Text.RegularExpressions.Regex.Escape( shared ) ).Count );
	}

	[Fact]
	public void FileNamesFollowTheGame()
	{
		Assert.Equal( "death_s_recollection.cscard", CardFile.FileName( "Death's Recollection" ) );
		Assert.Equal( "new_card.cscard", CardFile.FileName( "  " ) );
	}

	/// <summary>RULE (Niduus 2026-12-11): every Quick Cast card wears the Quick Cast background, picked by type.</summary>
	[Fact]
	public void QuickCastCardsWearTheQuickCastBackground()
	{
		var card = CardParts.NewCard( "Fire" );
		card.Types = new() { "QuickCast" };
		Assert.Equal( CardDefinition.QuickCastBackground, card.Background );
		Assert.Contains( CardChecks.Run( card ), r => r.Message.Contains( "Quick Cast background" ) );
		CardParts.ApplyLook( card );
		Assert.Equal( CardDefinition.QuickCastBackground, card.StoredBackground );
		Assert.DoesNotContain( CardChecks.Run( card ), r => r.Message.Contains( "Quick Cast background" ) );
		Assert.NotNull( Game.Resolve( card.Background ) );
		var wrong = Game.LoadCards().Select( c => c.Card ).Where( c => c.IsQuickCast && !c.IsToken && c.StoredBackground != CardDefinition.QuickCastBackground ).Select( c => c.Name ).ToList();
		Assert.True( wrong.Count == 0, "Quick Casts without the Quick Cast background: " + string.Join( ", ", wrong ) );
	}

	[Fact]
	public void NewCardHasItsLookAndPassesChecksButIdAndArt()
	{
		var card = CardParts.NewCard( "Ice" );
		Assert.Equal( "ui/card/backgrounds/icebackground.png", card.Background );
		Assert.Equal( "ui/card/class/ice.png", card.ClassIcon );
		Assert.NotNull( Game.Resolve( card.Background ) );
		Assert.NotNull( Game.Resolve( card.TypeIcon ) );
		var problems = CardChecks.Run( card, Game ).Where( c => c.Level == CheckLevel.Problem ).ToList();
		Assert.Empty( problems );
	}

	[Fact]
	public void PublishAddsAnOfficialCard()
	{
		var root = Path.Combine( Path.GetTempPath(), "cscrafter-" + Guid.NewGuid().ToString( "N" ) );
		Directory.CreateDirectory( Path.Combine( root, "Assets", "cards", "fire" ) );
		// The editor once saved the export list as null; publishing puts it back.
		File.WriteAllText( Path.Combine( root, GameFolder.ProjectFile ), "{\n  \"Resources\": null,\n  \"Title\": \"x\"\n}" );
		var existing = CardParts.NewCard();
		existing.Id = 41;
		existing.Name = "Old Flame";
		CardFile.Save( existing, Path.Combine( root, "Assets", "cards", "fire", "old_flame.cscard" ) );
		var art = Path.Combine( root, "art.png" );
		File.WriteAllBytes( art, new byte[] { 1, 2, 3 } );
		try
		{
			var game = GameFolder.At( root );
			var card = CardParts.NewCard( "Fire" );
			card.Name = "Ember Test";
			card.Artwork = art;
			var result = game.Publish( card );
			Assert.Equal( Path.Combine( game.CardsFolder, "fire", "ember_test.cscard" ), result.CardFile );
			var saved = CardFile.Load( result.CardFile );
			Assert.Equal( 42, saved.Id );
			Assert.Equal( "Fire", saved.Collection );
			Assert.False( saved.IsCustom );
			Assert.True( saved.IsPlayable );
			Assert.Equal( "cards/art/ember_test.png", saved.Artwork );
			Assert.NotNull( game.Resolve( saved.Artwork ) );
			Assert.True( result.ExportListFixed );
			Assert.Contains( "cards/*", File.ReadAllText( Path.Combine( root, GameFolder.ProjectFile ) ) );

			// Publishing it again from where it lives keeps its ID and file.
			var again = game.Publish( saved, result.CardFile );
			Assert.Equal( 42, again.Card.Id );
			Assert.Equal( result.CardFile, again.CardFile );
		}
		finally
		{
			Directory.Delete( root, true );
		}
	}

	[Fact]
	public void CollectionsAndIdsFollowTheGame()
	{
		var spirit = CardParts.NewCard();
		spirit.Types = new() { "Spirit" };
		Assert.Equal( "Spirit", GameFolder.CollectionFor( spirit ) );
		Assert.Equal( "Light", GameFolder.CollectionFor( CardParts.NewCard( "Sun" ) ) );
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		var next = GameFolder.NextId( CardParts.NewCard(), cards );
		Assert.DoesNotContain( cards, c => c.Id == next );
		Assert.True( next < 1000 );
		Assert.True( GameFolder.NextId( spirit, cards ) > 10000 );
	}

	/// <summary>"Also considered" statements join in one sentence (Niduus, 2026-11-28).</summary>
	[Fact]
	public void NyxaraConsideredLinesJoin()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "The All-Inspiring Nyxara" );
		var considered = card.Effects.First( e => e.Section == EffectSection.Considered && e.HasOperations );
		Assert.Equal( "This card is also a \"Knight\" card, and is Embraced and Light.", CsCardCrafter.Core.Text.EffectWriter.Write( card, considered ) );
		Assert.StartsWith( "{BEG}This card is also a \"Knight\" card, and is Embraced and Light.{END}{BEG}You can Fusion Cast", CsCardCrafter.Core.Text.CardWriter.Description( card ) );
		// A blockless Considered line beside a block one writes nothing: the block line carries both.
		card.Effects.Insert( 1, new CardEffect { Section = EffectSection.Considered } );
		Assert.Equal( "", CsCardCrafter.Core.Text.EffectWriter.Write( card, card.Effects[1] ) );
		Assert.StartsWith( "{BEG}This card is also a \"Knight\" card, and is Embraced and Light.{END}{BEG}You can Fusion Cast", CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
	}

	/// <summary>Kitharas Lamia (game v0.8.139): the auto-written grant prints Frontline's Shield count.</summary>
	[Fact]
	public void LamiaGrantsFrontlineTwo()
	{
		var lamia = Game.LoadCards().First( c => c.Card.Name == "Kitharas Lamia" ).Card;
		var text = CsCardCrafter.Core.Text.CardWriter.Description( lamia, keepTyped: false );
		Assert.Contains( "\"Kitharas\" cards you control gain Frontline 2.", text );
		Assert.DoesNotContain( "Anchored", text );
	}

	/// <summary>
	/// Kitharas Umbella (Niduus's design, 2026-11-29, game v0.8.140): the "exactly 4 Light Mana, or a listed 4 Light card
	/// on your Battlefield" condition, the listed-cost Select and Draw that is skipped when nothing fits, the Crimson
	/// lock for the rest of the turn and "it and this card gain Anchored 2 Rounds".
	/// </summary>
	[Fact]
	public void UmbellaWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Kitharas Umbella" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations && e.Section != EffectSection.Keyword ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
		Assert.Equal( "Series", CsCardCrafter.Core.Cards.GameFolder.CollectionFor( card ) );
	}

	/// <summary>
	/// Amblawhale (Niduus's Spirit, 2026-11-30, game v0.8.148): the Void from your hand as a cost, the draw that shares
	/// a Mastery with the Voided card, and the lock to that Mastery for the rest of the turn.
	/// </summary>
	[Fact]
	public void AmblawhaleWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Amblawhale" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ) );
		Assert.Equal( "Spirit", CsCardCrafter.Core.Cards.GameFolder.CollectionFor( card ) );
	}

	/// <summary>Anti-Anchored (Niduus, 2026-11-30, game v0.8.161) is a keyword-line keyword: Shurigana prints "Anti-Anchored, Renounce."</summary>
	[Fact]
	public void AntiAnchoredIsAKeyword()
	{
		Assert.Equal( "Anti-Anchored", CsCardCrafter.Core.Text.KeywordLine.KeywordOf( "Anti-Anchored" ) );
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Shurigana, the First Hatchling" );
		Assert.StartsWith( "{BEG}Anti-Anchored, Renounce.{END}", card.Description );
	}

	/// <summary>
	/// Shaang and the lore cards v2 (Niduus, 2026-11-30, game v0.8.160): Guard, Intercept, Seal 1 Reality, the Ruine
	/// State, the partner Evade Cast, the reveal-or-on-field Mana gain and the Rounds Mastery lock. The writer makes each
	/// effect's words, and the card's text (with its limit line) is the writer's.
	/// </summary>
	[Theory]
	[InlineData( "Shaang the Defender of all Realities" )]
	[InlineData( "Enter the Ruine State" )]
	[InlineData( "The Love of Two Knights" )]
	[InlineData( "Shurigana, the First Hatchling" )]
	[InlineData( "Baby Yharon" )]
	[InlineData( "Grandmaster of the Abyssal Seal" )]
	public void LoreV2WritesItsText( string name )
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == name );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations && e.Section is not (EffectSection.Keyword or EffectSection.Flavor) ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ) );
	}

	/// <summary>
	/// The Kitharas v3 review (game v0.8.159): Bound, Exclusive Fusion Cast with 2 or 3 Kitharas Fusions, the duos'
	/// Elude Cast from the hand, Ahziael gaining its attachments' keywords. The writer makes the rebuilt effects' words
	/// (Abyss and Persistent effects keep their typed wording, as in the redesign test above).
	/// </summary>
	[Theory]
	[InlineData( "Ahziael, the True Form of Kitharas" )]
	[InlineData( "Kitharas Hexation" )]
	[InlineData( "Kitharas Tribute" )]
	[InlineData( "Kitharas Sentence" )]
	[InlineData( "Kitharas Devourer" )]
	[InlineData( "Kitharas Was Silenced" )]
	[InlineData( "Kitharas Hart" )]
	[InlineData( "Kitharas Hydra" )]
	[InlineData( "Kitharas Libra" )]
	[InlineData( "Kitharas Mythis" )]
	[InlineData( "Kitharas Shade" )]
	[InlineData( "Kitharas Roc" )]
	[InlineData( "Kitharas Jackal" )]
	[InlineData( "Kitharas Wraith" )]
	[InlineData( "Kitharas Moon" )]
	[InlineData( "Kitharas Lamia" )]
	public void KitharasV3WritesItsText( string name )
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == name );
		var rebuilt = card.Effects.Where( e => e.HasOperations && (e.Section is EffectSection.FusionMaterial or EffectSection.Battlefield
			|| e.Section == EffectSection.Hand && e.Then.Any( t => t.Op is "OP_EludeCastSelf" )
			|| e.Section == EffectSection.Field && e.Text.Length > 0 && !e.Text.StartsWith( "While this card is on the Battlefield" )) ).ToList();
		foreach ( var effect in rebuilt )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		// Bound prints in the keyword line with its list, and the line reads back as keywords.
		if ( !card.Keywords.Contains( "Bound" ) )
			return;
		var line = CsCardCrafter.Core.Text.KeywordLine.Ensure( card, CsCardCrafter.Core.Text.KeywordLine.Remove( card.Description, "Bound" ) );
		Assert.Contains( "{BEG}Bound: ", line );
		Assert.Equal( card.Description.Split( "{END}" )[0], line.Split( "{END}" )[0] );
	}

	/// <summary>
	/// Kitharas Duos (Niduus 2026-12-25, game v0.8.419): the Elude discard takes any other Crimson or Mastery card
	/// (Kitharas cards too) and the Elude Cast self NoCombat switch prints "and it can not declare Combat this turn".
	/// </summary>
	[Fact]
	public void KitharasDuoEludeNoCombatWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Kitharas Wraith" );
		var elude = card.Effects.First( e => e.Section == EffectSection.Hand && e.Then.Any( t => t.Op is "OP_EludeCastSelf" ) );
		var text = CsCardCrafter.Core.Text.EffectWriter.Write( card, elude );
		Assert.StartsWith( "You can discard 1 other Select Crimson or ", text );
		Assert.EndsWith( "and it can not declare Combat this turn.", text );
	}

	/// <summary>
	/// Endymion, Defender of the Skies (Niduus 2026-12-05, game v0.8.258): every effect is written from its blocks,
	/// the optional "sent to the Abyss" trigger keeps its colon ("...: You can ..."), and the new blocks are there.
	/// </summary>
	[Fact]
	public void EndymionWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Endymion, Defender of the Skies" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations && e.Section is not (EffectSection.Keyword or EffectSection.Flavor) ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ) );
		Assert.StartsWith( "{BEG}Guard 700, Savior.{END}", card.Description );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_Savior" ) );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_NamedGainCombatPerCount" ) );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_NextCastCostsLess" ).Params, p => p.Key == "Name" );
	}

	/// <summary>
	/// Noxius, the Protector of the Unknown (Niduus 2026-12-05, game v0.8.259): "Target caster mills 3", and the Haunt
	/// effect's typed mill + "that many" damage read "they mill 1, and if it is a Damage type card, they take 300 ...".
	/// </summary>
	[Fact]
	public void NoxiusWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Noxius, the Protector of the Unknown" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations && e.Section is not (EffectSection.Keyword or EffectSection.Flavor) ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ) );
		Assert.Contains( "{BEG}When this card arrives on the Battlefield: Target caster mills 3.{END}", card.Description );
		Assert.Contains( ChaosSpells.Rules.Who.TargetCaster, ChaosSpells.Rules.Who.All );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_Mill" ).Params, p => p.Key == "Count" );
		// More than one card milled: "for each ... milled this way".
		var mill = new OperationBlock { Op = "OP_Mill", Params = { ["Amount"] = "3", ["Who"] = "target caster", ["Count"] = "Damage" } };
		var hit = new OperationBlock { Op = "OP_DealDamage", Params = { ["Amount"] = "that many", ["Per"] = "250", ["Mastery"] = "Shadow", ["Who"] = "target caster" } };
		Assert.Equal( "target caster mills 3, then they take 250 Shadow damage for each Damage type card milled this way", CsCardCrafter.Core.Text.OracleText.MillThenDamage( mill, hit ) );
	}

	/// <summary>
	/// Lumeos the Offering (game v0.8.253): the trigger filter reads "a Damage type card's effect", and the lock that
	/// follows the negate stays in the same sentence.
	/// </summary>
	[Fact]
	public void LumeosTheOfferingWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Lumeos the Offering" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		var field = card.Effects.First( e => e.Section == EffectSection.Field );
		Assert.StartsWith( "While this card is on the field, when an enemy activates a Damage type card's effect, you can Void this card: Negate that activation, then for the rest of this turn,", field.Text );
		Assert.Equal( card.Description, CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "{END}{BEG}", "{END}\n{BEG}" ) );
		Assert.Contains( "{BEG}You can only activate \"Lumeos the Offering\"'s Field effect once per turn.{END}", card.Description );
	}

	/// <summary>
	/// Family United: Unbreakable Vow (Niduus 2026-12-19, game v0.8.388): three Masteries in one line, the Exclusive
	/// Fusion Cast with the different-Masteries rule, one perk line per attached family member, the attack reservation
	/// with no choice (it loses the first damage type left, Niduus 2026-12-20, v0.8.389), and five damage types in one Combat list.
	/// </summary>
	[Fact]
	public void FamilyUnitedWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Family United: Unbreakable Vow" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Contains( "{BEG}This card is Embraced, Ice and Fire.{END}", card.Description );
		Assert.Contains( "{BEG}Exclusive Fusion Cast: Fusion Cast this card from your hand, using 1 \"Chaos Dragon\" card and 2 or more \"Knight\" cards from your hand or field as materials, 2 of which must be Embraced, Ice or Fire cards of different Masteries.{END}", card.Description );
		Assert.Contains( "{BEG}While a \"Cyndr\" card is attached to this card, this card's Combat hits every enemy.{END}", card.Description );
		Assert.Contains( "{BEG}After this card attacks, you can detach 1 attachment from this card: It can attack again during your next Battle Stage, and it permanently loses the first damage type left in its Combat.{END}", card.Description );
		Assert.Contains( "{BEG}Combat: 420 Light, 420 Masterless, 420 Embraced, 420 Ice and 420 Fire damage to target enemy.{END}", card.Description );
		Assert.Equal( card.Description, CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "{END}{BEG}", "{END}\n{BEG}" ) );
	}

	/// <summary>
	/// Menace (Niduus 2026-12-13, game v0.8.387): the Mend and the any-Mastery Cast Mantle for target enemy read as one
	/// gift, and the Mantle "destroys" rather than "negates". The other Cast Mantles keep their words.
	/// </summary>
	[Fact]
	public void MenaceWritesItsText()
	{
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		var card = cards.First( c => c.Name == "Menace" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( "{BEG}Give 1 Mend and one Menace Mantle to target enemy: Destroy the next card they Cast, and they get its mana back.{END}", card.Description );
		Assert.Equal( card.Description, CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "{END}{BEG}", "{END}\n{BEG}" ) );
		var fire = cards.First( c => c.Name == "Fire Cast Mantle" );
		foreach ( var effect in fire.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( fire, effect ) );
	}

	/// <summary>
	/// The Loyal Phoenix (Niduus 2026-12-31, game v0.8.456): every line is the crafter's own: the keyword line with timed
	/// Anchored and Sanctified, "Declare 1 Mastery ...; if you can not, you lose the Conflict", the Combat soak, the
	/// "card of the Declared Mastery" tribute, "Declared Mastery damage (+125 per card of the Declared Mastery in every
	/// Abyss and Void)" and the Abyss comeback, and the joined end note.
	/// </summary>
	/// <summary>
	/// Phantasmal Beast - Ariseheart (Niduus 2027-01-02): its X Cards cost became X Light Mana, and the card rule block
	/// "X is all your Light Mana" says what X is; the text the writer makes matches the card.
	/// </summary>
	[Fact]
	public void AriseheartXIsAllLightMana()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Phantasmal Beast - Ariseheart" );
		Assert.DoesNotContain( card.Costs, c => c.Icon.Contains( "card_new" ) );
		Assert.Contains( card.Costs, c => c.Icon.Contains( "newtestmana" ) && c.Amount == "X" );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_XIsAllLight" ) );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Contains( "{BEG}X is all your Light Mana (1 or more).{END}", card.Description );
	}

	/// <summary>
	/// The Phoenix Quick Casts that cost X Cards (Niduus 2027-01-02: every X card but The Loyal Phoenix) cost X Light
	/// Mana now, all of it, and print what X is; The Loyal Phoenix keeps X Cards.
	/// </summary>
	[Fact]
	public void PhoenixQuickCastCosts()
	{
		// Niduus 2027-01-02 (game v0.8.539): Taming 2 Light Mana, Destruction 10% HP, Desperate Calling free.
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		var taming = cards.First( c => c.Name == "Taming the Phoenix" );
		Assert.Contains( taming.Costs, c => c.Icon.Contains( "newtestmana" ) && c.Amount == "2" );
		var destruction = cards.First( c => c.Name == "Destruction of the Phoenix" );
		Assert.Contains( destruction.Costs, c => c.Icon.Contains( "currenthp" ) && c.Amount == "10%" );
		Assert.Empty( cards.First( c => c.Name == "Desperate Calling of the Phoenix" ).Costs );
		foreach ( var name in new[] { "Destruction of the Phoenix", "Taming the Phoenix", "Desperate Calling of the Phoenix" } )
		{
			var card = cards.First( c => c.Name == name );
			foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
				Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
			Assert.DoesNotContain( "X is all your Light Mana", card.Description );
			Assert.Equal( card.Description, CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "{END}{BEG}", "{END}\n{BEG}" ) );
		}
		Assert.Contains( cards.First( c => c.Name == "The Loyal Phoenix" ).Costs, c => c.Icon.Contains( "card_new" ) && c.Amount == "X" );
	}

	[Fact]
	public void LoyalPhoenixWritesItsText()
	{
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		var card = cards.First( c => c.Name == "The Loyal Phoenix" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description, CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "{END}{BEG}", "{END}\n{BEG}" ) );
		foreach ( var id in new[] { "OP_DeclareMastery", "OP_SoakWithCombat", "OP_CombatDeclaredMastery", "OP_GainTributedCombat", "OP_WhenDeclaredMasterySentToAbyss", "OP_EvadeCastOrReturnSelf" } )
			Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( id ) );
		// "Anchored 2 turns" and "Sanctified 1" (Niduus 2026-12-31): the keyword line and the OP_Anchored Turns / OP_Sanctified Word switches agree.
		Assert.StartsWith( "Unbound, Anchored 2 turns, Sanctified 1, Pure", card.Effects[0].Text );
		Assert.Equal( "Anchored 2 turns", CsCardCrafter.Core.Text.KeywordLine.Phrase( card, "Anchored" ) );
	}

	/// <summary>
	/// Speak My Name (Niduus's Spirit, 2026-12-31): its one OP_SpeakName block writes the whole text, and the Penalty
	/// switch drops the Void line.
	/// </summary>
	[Fact]
	public void SpeakMyNameWritesItsText()
	{
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		var card = cards.First( c => c.Name == "Speak My Name" );
		Assert.Equal( 2, card.SpiritPoints );
		Assert.Equal( 2, card.SpiritUses );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description, CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "{END}{BEG}", "{END}\n{BEG}" ) );
		var block = ChaosSpells.Rules.BlockRegistry.Get( "OP_SpeakName" );
		Assert.NotNull( block );
		var noPenalty = new ChaosSpells.Cards.OperationBlock { Op = "OP_SpeakName", Params = { ["Penalty"] = "false" } };
		Assert.DoesNotContain( "Void every copy", block.Text( noPenalty ) );
		// Niduus 2027-01-01: the other players reveal first; you can only once at least 1 of them did.
		Assert.Contains( "each other player, in turn order", card.Effects[0].Text );
		Assert.Contains( "If at least 1 did, you can do the same", card.Effects[0].Text );
		Assert.Contains( "If no other player revealed a card", card.Effects[0].Text );
	}

	/// <summary>
	/// The Phoenix support Quick Casts (Niduus 2026-12-31): Calling, Desperate Calling and Destruction of the Phoenix write
	/// every line themselves, including 'Draw 1 "The Loyal Phoenix"' (a whole card's name reads as that card, not "Select
	/// and Draw"), the Combat window's "after its boons resolve" and the negate of only your share of that Combat.
	/// </summary>
	[Fact]
	public void DarknessWritesItsText()
	{
		// Darkness (game v0.8.532, Niduus 2027-01-02): "Less" and "Alluria" support, Evade Cast only.
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		var card = cards.First( c => c.Name == "Darkness" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations && e.Section != ChaosSpells.Cards.EffectSection.Option ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description, CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "{END}{BEG}", "{END}\n{BEG}" ) );
		Assert.Contains( "This card can only be Evade Cast, and can not be Cast or Activated while \"Alluria\" is on the field.", card.Description );
		Assert.Contains( "You can reveal 1 Select \"Less\" card from your hand or Deck and send it to the Abyss: Evade Cast this card.", card.Description );
		Assert.Contains( "Select and Draw 1 \"Alluria\" card or up to 2 \"Less\" cards from your Deck.", card.Description );
		foreach ( var id in new[] { "OP_OnlyEvadeCast", "OP_LockedWhileNamedOnField" } )
			Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( id ) );
		Assert.False( ChaosSpells.Board.BoardPreview.Called( cards.First( c => c.Name == "Blessings of the Phoenix" ), "Less" ) );
		Assert.True( ChaosSpells.Board.BoardPreview.Called( cards.First( c => c.Name == "Sightless Lash" ), "Less" ) );
		// Tyirius keeps its two different options in full.
		Assert.Contains( "tribute 1 other target card you control or take 500 Fire damage", cards.First( c => c.Name == "Tyirius, the Banished Tyrant" ).Description );
	}

	[Fact]
	public void DomainOfTheSkyGodWritesItsText()
	{
		// The Domain of the Sky God (Niduus 2027-01-02, game v0.8.536/537): the cast Combat loss block.
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		var card = cards.First( c => c.Name == "The Domain of the Sky God" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description, CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "{END}{BEG}", "{END}\n{BEG}" ) );
		Assert.StartsWith( "{BEG}<i>\"Xezerist\"</i>{END}", card.Description );
		Assert.Contains( "each time a Damage type card is Cast, it loses 800 Combat. If its Combat is 0 or drops to 0, return it to its owner's Hand, or Negate it instead if it was Evade Cast or Elude Cast.", card.Description );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_CastLosesCombat" ) );
	}

	[Fact]
	public void PhoenixSupportWritesItsText()
	{
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		foreach ( var name in new[] { "Calling of the Phoenix", "Desperate Calling of the Phoenix", "Destruction of the Phoenix", "Temple of the Phoenix", "Tributes to the Phoenix", "Taming the Phoenix", "Mending the Phoenix", "Last Rites of the Phoenix", "Armaments of the Phoenix", "Blessings of the Phoenix", "Phoenix Domain", "The Loyal Phoenix", "Revival of the Phoenix", "Blaze of the Phoenix", "Phoenix Strike" } )
		{
			var card = cards.First( c => c.Name == name );
			foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
				Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
			Assert.Equal( card.Description, CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "{END}{BEG}", "{END}\n{BEG}" ) );
		}
		foreach ( var id in new[] { "OP_IfThenCanAct", "OP_IfCombatMasteryUndeclared", "OP_NegateCombatAgainstYou", "OP_ChosenGainsCombatPercentHp", "OP_ChosenEndStageToAbyss", "OP_IfActivatedThisTurn", "OP_NamedCombatsThenTribute", "OP_CostRevealHandCards", "OP_TributeRevealedDeclared", "OP_HealTributedCombat", "OP_TributeToVoidThenReturn", "OP_CostDestroyAmpBoons", "OP_GiveBoonsTributedCombat", "OP_IfDeclaredMatchSentThisTurn", "OP_AnchoredGrowsOnCast", "OP_ImmovableWhileNamed", "OP_WhenNamedUsedAsMaterial", "OP_DetachAndEvadeCastIt", "OP_CostDomainSelf", "OP_SelectAndDrawIncluding", "OP_SendNamedToAbyss", "OP_DiscardHandExcept", "OP_RevealDrawnPayReturn", "OP_CostSendNamedToAbyss", "OP_GainSentFieldCombat", "OP_AnyMoment", "OP_RedeclareOnce", "OP_WhenEnemySendsToAbyss", "OP_RedirectTargetToNamed" } )
			Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( id ) );
		// The series rewrite (game v0.8.523, Niduus 2027-01-01).
		foreach ( var id in new[] { "OP_DestroyNamedForCombat", "OP_SaveNamedByVoiding", "OP_NegatedReturnsToHand", "OP_SplitToDeckAndHand", "OP_OnlyIfYouControlNamed" } )
			Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( id ) );
		// Phoenix Strike (game v0.8.528, Niduus 2027-01-02).
		foreach ( var id in new[] { "OP_RevealTopCard", "OP_NamedGainsChosenCombat", "OP_ChosenDoubledNextTurn" } )
			Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( id ) );
		var strike = cards.First( c => c.Name == "Phoenix Strike" ).Description;
		Assert.Contains( "While you control \"The Loyal Phoenix\": Target enemy reveals the top card of their Main Deck; if it is a Damage type card,", strike );
		Assert.Contains( "While this card and \"The Loyal Phoenix\" are in your Abyss, you can Void this card: Evade Cast 1 \"The Loyal Phoenix\" from your Abyss, then its Combat is doubled during your next turn.", strike );
		var calling = cards.First( c => c.Name == "Calling of the Phoenix" );
		Assert.Contains( "You can tribute 2 Select cards in your hand: Evade Cast 1 \"The Loyal Phoenix\" from your hand, Deck or Abyss.", calling.Description );
		Assert.Contains( "While this card is in your hand, if a \"The Loyal Phoenix\" you control would be destroyed or its Cast negated, you can Void this card instead.", calling.Description );
		Assert.Contains( "If the Cast of this card is negated, discard 1 card, then return this card to your hand instead.", cards.First( c => c.Name == "The Loyal Phoenix" ).Description );
		Assert.Contains( "then deal damage equal to its Combat to all enemies, as its Declared Mastery damage.", cards.First( c => c.Name == "Destruction of the Phoenix" ).Description );
		Assert.Contains( "return 1 to your Deck and the other to your hand, then you draw 1 card.", cards.First( c => c.Name == "Mending the Phoenix" ).Description );
		Assert.Contains( "Select and Draw up to 2 \"Phoenix\" cards from your Deck or Abyss (Excluding this card) and reveal them; if \"The Loyal Phoenix\" was among them,", cards.First( c => c.Name == "Temple of the Phoenix" ).Description );
		Assert.Contains( "(Excluding \"The Loyal Phoenix\")", cards.First( c => c.Name == "Tributes to the Phoenix" ).Description );
		Assert.Contains( "You can only activate this card once per turn and twice per Conflict.", cards.First( c => c.Name == "Last Rites of the Phoenix" ).Description );
		Assert.Contains( "up to 3 differently named \"Phoenix\" Quick Cast cards", cards.First( c => c.Name == "Taming the Phoenix" ).Description );
		var armaments = cards.First( c => c.Name == "Armaments of the Phoenix" ).Description;
		Assert.Contains( "{BEG}You can reveal this card in your hand: Choose one —\n1) Destroy all Amp boons on yourself: Tribute 1 target \"The Loyal Phoenix\" on the field, then you gain two Shields equal to its Combat.", armaments );
		Assert.Contains( "of different Card Types from your Deck", armaments );
		Assert.Contains( "once per turn and 3 times per Conflict.", armaments );
		var blessings = cards.First( c => c.Name == "Blessings of the Phoenix" ).Description;
		Assert.DoesNotContain( "Anchored Round (up to", blessings );
		Assert.Contains( "you can Void this card and sacrifice 16% of your HP: Return 1 target \"The Loyal Phoenix\" from your Void to your Deck.", blessings );
		var domain = cards.First( c => c.Name == "Phoenix Domain" ).Description;
		Assert.Contains( "While this card is your Domain, you can tribute this card: Evade Cast 1 \"The Loyal Phoenix\" from your hand, Deck or Abyss.", domain );
		Assert.Contains( "Select and Draw up to 3 differently named \"Phoenix\" cards from your Deck or Abyss that were not Cast or activated this turn, then if \"The Loyal Phoenix\" is among them, you can send it to the Abyss instead.", domain );
		// The Abyss as the launch pad (game v0.8.534, Niduus 2027-01-02).
		foreach ( var id in new[] { "OP_SendDrawnNamedToAbyss", "OP_KeepDeclarationOnRise", "OP_IfRoseFromAbyss", "OP_GainCombatPerNamedInPiles" } )
			Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( id ) );
		var bird = cards.First( c => c.Name == "The Loyal Phoenix" ).Description;
		Assert.Contains( "{BEG}If this card is Evade Cast from your Abyss, it gains 125 Combat for each \"Phoenix\" card in your Abyss and Void.{END}", bird );
		Assert.Contains( "it can keep the Mastery it last Declared instead of Declaring.", bird );
		Assert.Contains( "if \"The Loyal Phoenix\" was among them, you can send it to the Abyss instead, then you can Return 1 target Quick Cast card", cards.First( c => c.Name == "Temple of the Phoenix" ).Description );
		Assert.Contains( "if \"The Loyal Phoenix\" was among them, you can send it to the Abyss instead, then Select and Draw 1 Quick Cast card", armaments );
		Assert.Contains( "from your hand, Main Deck or field to the Abyss", cards.First( c => c.Name == "Revival of the Phoenix" ).Description );
		Assert.Contains( "(Excluding \"The Loyal Phoenix\"): Evade Cast 1 \"The Loyal Phoenix\" from your Abyss.", cards.First( c => c.Name == "Blaze of the Phoenix" ).Description );
		Assert.Contains( "2) Send 1 \"The Loyal Phoenix\" from your hand or Deck to the Abyss, then Select and Draw 1 \"Phoenix\" Quick Cast card from your Deck", cards.First( c => c.Name == "Desperate Calling of the Phoenix" ).Description );
		Assert.Contains( "You can tribute it, sending it to the Abyss. After that effect resolves, you can Evade Cast 1 \"The Loyal Phoenix\" from your Abyss;", cards.First( c => c.Name == "Last Rites of the Phoenix" ).Description );
		Assert.Contains( "You can only activate 1 of this card's effects per turn.", domain );
		Assert.DoesNotContain( "can not leave the field", domain );
		var blaze = cards.First( c => c.Name == "Blaze of the Phoenix" ).Description;
		Assert.Contains( "then if that \"The Loyal Phoenix\" was sent from the field, Heal X (X = its Combat).", blaze );
		var revival = cards.First( c => c.Name == "Revival of the Phoenix" ).Description;
		Assert.Contains( "You can send 1 \"The Loyal Phoenix\" from your hand, Main Deck or field to the Abyss, then Select and Draw 1 \"Phoenix\" card from your Deck (Excluding \"The Loyal Phoenix\" and this card).", revival );
		Assert.Contains( "then if you control \"The Loyal Phoenix\", return up to 1 target Quick Cast card from your Void to your Deck.", revival );
	}

	/// <summary>Replication (game v0.8.477): copies another Quick Cast's effect by Voiding it; its own name fills "[name]".</summary>
	[Fact]
	public void ReplicationWritesItsText()
	{
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		var card = cards.First( c => c.Name == "Replication" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description, CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "{END}{BEG}", "{END}\n{BEG}" ) );
		Assert.Contains( "You can Void 1 Select Quick Cast card from your hand or Abyss (Excluding \"Replication\"): Activate that card's effect as this card's effect.", card.Description );
		Assert.Contains( "You can only activate this card once per turn and 3 times per Conflict.", card.Description );
		foreach ( var id in new[] { "OP_Replicate", "OP_VoidReplicated" } )
			Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( id ) );
	}

	/// <summary>
	/// Twisted Bloom and Twisted Garden (Niduus 2026-12-22, game v0.8.398): every line is the crafter's own, including the
	/// Declare block, "in every Abyss and Void", 'or 1 card with this card's Declared name', "While this card is in your
	/// Abyss and ... is the Domain", and the end note "its Abyss effect twice per Conflict" from an OP_TimesPerTurn cost.
	/// </summary>
	[Fact]
	public void TwistedCardsWriteTheirText()
	{
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		foreach ( var name in new[] { "Twisted Bloom", "Twisted Garden" } )
		{
			var card = cards.First( c => c.Name == name );
			foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
				Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
			Assert.Equal( card.Description, CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "{END}{BEG}", "{END}\n{BEG}" ) );
		}
		var bloom = cards.First( c => c.Name == "Twisted Bloom" );
		Assert.Contains( "+100 per card in every Abyss and Void", bloom.Description );
		Assert.Contains( "While this card is in your Abyss and \"Twisted Garden\" is the Domain", bloom.Description );
		Assert.Contains( "its Abyss effect twice per Conflict.", bloom.Description );
		Assert.Contains( "When this card arrives on the Battlefield: You can Select and Draw", bloom.Description );
		Assert.Contains( "While this card is on the Battlefield, you can Select and Draw 1 \"Twisted\" card, or 1 card with this card's Declared name, from your Deck or Abyss, then tribute this card.", bloom.Description );
		var garden = cards.First( c => c.Name == "Twisted Garden" );
		Assert.Contains( "this card's Domain damage effect once per turn", garden.Description );
		Assert.DoesNotContain( "Would you like a flower", garden.Description );
	}

	/// <summary>
	/// Wyntr the Twin of Bravery / Cyndr the Twin of Courage (Niduus 2026-12-06, game v0.8.261): every line is written by
	/// the crafter word for word as approved ("also a "Knight" and "Ruler" card", "While this card is Frozen, ...",
	/// "you can tribute 1 of your Shields" on an answer, "one 300 Shield per ...", the "; ... it hits all enemies
	/// instead. Then ..." Combat), and the new blocks are registered.
	/// </summary>
	[Fact]
	public void TwinsWriteTheirText()
	{
		foreach ( var name in new[] { "Wyntr the Twin of Bravery", "Cyndr the Twin of Courage" } )
		{
			var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == name );
			foreach ( var effect in card.Effects.Where( e => e.HasOperations || e.Section == EffectSection.Combat ) )
				Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
			Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "}\n{", "}{" ) );
			Assert.Contains( "{BEG}This card is also a \"Knight\" and \"Ruler\" card.{END}", card.Description );
		}
		var wyntr = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Wyntr the Twin of Bravery" );
		Assert.Contains( "{BEG}When this card arrives on the Battlefield: You gain one 300 Shield per differently named \"Yharim\" card on your field and in your Abyss.{END}", wyntr.Description );
		Assert.Contains( "{BEG}While this card is Frozen, \"Yharon\" cards you control can not be destroyed by enemy card effects.{END}", wyntr.Description );
		Assert.Contains( "when an enemy targets a \"Yharon\" card you control, you can tribute 1 of your Shields: That effect does not affect that card.", wyntr.Description );
		Assert.Contains( "{BEG}Combat: 800 Ice damage to target enemy; if you control a \"Nyxara\" card, it hits all enemies instead, then Freeze 1 target card you control until the start of your next Round.{END}", wyntr.Description );
		foreach ( var op in new[] { "OP_FusionSubstitute", "OP_GiveBoonPerNamed", "OP_NamedNotDestroyed", "OP_HitsAllIfControl", "OP_TriggerSkipsThatCard", "OP_NamedCombatOverTime", "OP_CostTakeDamage", "OP_TargetNamedGainsCombat", "OP_CostReturnNamedToHand" } )
			Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( op ) );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_EvadeCastFrom" ).Params, p => p.Key == "Different" );
	}
	/// <summary>
	/// Forbidden Ritual (Niduus 2026-12-06, game v0.8.262): the legal Evade Cast reaches any Abyss, excludes its own name,
	/// goes to the Battlefield and pays X; the keyword it grants applies only to a Damage type card.
	/// </summary>
	[Fact]
	public void ForbiddenRitualWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Forbidden Ritual" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "}\n{", "}{" ) );
		Assert.Contains( "{BEG}Target 1 legal card in any Abyss (Excluding this card), Evade Cast it to your Battlefield (X is that card's Light Mana cost), then if it is a Damage type card, it gains Anchored 2 Rounds.{END}", card.Description );
		Assert.Contains( "{BEG}You can only activate \"Forbidden Ritual\" once per turn.{END}", card.Description );
		foreach ( var key in new[] { "Whose", "ExcludeName", "Battlefield", "PayX" } )
			Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_EvadeCastLegal" ).Params, p => p.Key == key );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_CardGainsKeyword" ).Params, p => p.Key == "IfType" );
	}
	/// <summary>
	/// Old One's Shroud (Niduus 2026-12-06, game v0.8.264): "When you heal X or more from one Lifesteal" answers from the
	/// Abyss and the return-to-hand block can say "Add".
	/// </summary>
	[Fact]
	public void OldOnesShroudWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Old One's Shroud" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "}\n{", "}{" ) );
		Assert.Contains( "{BEG}While this card is in your Abyss, when you heal 1350 or more from one Lifesteal, you can add this card to your hand.{END}", card.Description );
		Assert.Contains( "{BEG}You can only activate \"Old One's Shroud\"'s Abyss effect once per Conflict.{END}", card.Description );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_QuickCastResponse" ).Params, p => p.Key == "AtLeast" );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_ReturnSourceToHand" ).Params, p => p.Key == "Word" );
	}
	/// <summary>
	/// Selfish Increase (Niduus 2026-12-07, game v0.8.280): the only-card-in-hand reveal makes it un-negatable this turn;
	/// its Cast Voids a Select card costing 1 or more from either deck and gains that Light Mana until the end of the turn.
	/// </summary>
	[Fact]
	public void SelfishIncreaseWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Selfish Increase" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "}\n{", "}{" ) );
		Assert.Contains( "{BEG}While this card is the only card in your hand, you can reveal this card: It can not be negated this turn.{END}", card.Description );
		Assert.Contains( "{BEG}Void 1 Select card with a listed Light Mana cost of 1 or more from your Deck, then you gain Light Mana equal to its listed Light Mana cost, and lose any of it you have not spent at the end of this turn.{END}", card.Description );
		Assert.Contains( "{BEG}You can only activate 1 \"Selfish Increase\" per Conflict.{END}", card.Description );
		foreach ( var op in new[] { "OP_IfOnlyCardInHand", "OP_CanNotBeNegatedThisTurn" } )
			Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( op ) );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_VoidSelectFromDeck" ).Params, p => p.Key == "MinLight" );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_GainLightOfChosen" ).Params, p => p.Key == "Temporary" );
	}
	/// <summary>
	/// Selfish World and Selfless World (Niduus 2026-12-11, game v0.8.342): every Selfish World Voids itself once its negate
	/// lands, and Selfless World negates any card, puts it on the bottom of its owner's Deck and gains half its Light cost.
	/// </summary>
	[Fact]
	public void SelfishWorldsVoidThemselves()
	{
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		foreach ( var card in cards.Where( c => c.Name.StartsWith( "Selfish World" ) || c.Name == "Selfless World" ) )
		{
			// The three Selfish Worlds keep their typed group words ("Elemental"); the writer still ends with the self-Void.
			foreach ( var effect in card.Effects.Where( e => e.HasOperations && e.Section == ChaosSpells.Cards.EffectSection.Hand ) )
				Assert.EndsWith( card.Name == "Selfless World" ? effect.Text : ": Negate that activation, and if you do, Void this card.", CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
			Assert.Contains( "and if you do, ", card.Description );
			Assert.Contains( "Void this card", card.Description );
		}
		var selfless = cards.First( c => c.Name == "Selfless World" );
		Assert.Contains( "{BEG}This card is also a \"Selfish World\" card.{END}", selfless.Description );
		// Bound for the Conflict: Masterless (Niduus 2026-12-11), like the other Selfish Worlds bind to their Masteries.
		Assert.StartsWith( "{BEG}Bound for the Conflict: Masterless.{END}", selfless.Description );
		Assert.Equal( selfless.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( selfless, keepTyped: true ).Replace( "}\n{", "}{" ) );
		Assert.Contains( "{BEG}When an enemy activates a card, you can reveal this card: Negate that activation, and if you do, put that card on the bottom of its owner's Deck, Void this card, and you gain Light Mana equal to half of that card's listed Light Mana cost (rounded down).{END}", selfless.Description );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_NegateResponseTrigger" ).Params, p => p.Key == "Self" );
		Assert.Contains( "Bottom of Deck", ChaosSpells.Rules.BlockRegistry.Get( "OP_NegateResponseTrigger" ).Params.First( p => p.Key == "Dispose" ).Choices );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_GainLightOfAnswered" ).Params, p => p.Key == "Percent" );
	}
	/// <summary>
	/// Tyirius, the Banished Tyrant (Niduus 2026-12-07, game v0.8.281): every line is written by the writer from its blocks,
	/// and the new blanks are in the crafter (enemy has more Damage cards, enemy Casts, Void answers, joined Choose one).
	/// </summary>
	[Fact]
	public void TyiriusWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Tyirius, the Banished Tyrant" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations && e.Section != ChaosSpells.Cards.EffectSection.Option ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "}\n{", "}{" ) );
		Assert.Contains( "{BEG}While this card is on the Battlefield, at the start of each of your Rounds, tribute 1 other target card you control or take 500 Fire damage.{END}", card.Description );
		Assert.Contains( "{BEG}While this card is in your Void, when a Fire or \"Knight\" card you control is destroyed, you can pay 800 HP: Evade Cast this card.{END}", card.Description );
		foreach ( var op in new[] { "OP_IfEnemyControlsMore", "OP_WhenEnemyCasts" } )
			Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( op ) );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_QuickCastResponse" ).Params, p => p.Key == "Fits" );
		Assert.Contains( "Void", ChaosSpells.Rules.BlockRegistry.Get( "OP_QuickCastResponse" ).Params.First( p => p.Key == "From" ).Choices );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_Choice" ).Params, p => p.Key == "Joined" );
	}
	/// <summary>
	/// The Albetta series (Niduus 2026-12-12, game v0.8.380): every line is written from its blocks, "During your Main
	/// Stage" reads on in lower case after the Battlefield lead, and 2 materials of one name read as a count.
	/// </summary>
	[Theory]
	[InlineData( "Albetta, the Hollow Page" )]
	[InlineData( "Albetta, the Ink Widow" )]
	[InlineData( "Albetta, the Final Hour" )]
	[InlineData( "Albetta, the Umbral Saint" )]
	[InlineData( "Albetta, Mother of Shades" )]
	public void AlbettaWritesItsText( string name )
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == name );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "}\n{", "}{" ) );
		if ( card.Deck == ChaosSpells.Cards.DeckKind.Main )
			Assert.Contains( "While this card is on the Battlefield, during your Main Stage, you can ", card.Description );
		foreach ( var op in new[] { "OP_DuringYourMainStage", "OP_GainManaOfListedCost", "OP_NoManaGainThisTurn" } )
			Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( op ) );
	}

	[Fact]
	public void MotherOfShadesCountsHerMaterials() =>
		Assert.Contains( "using 2 \"Albetta\" cards from your hand and/or field as materials",
			Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Albetta, Mother of Shades" ).Description );

	/// <summary>
	/// Stolen Stars (Niduus 2026-12-09, game v0.8.308): the new Steal Mana block writes "Steal 4 Light Mana from target
	/// enemy." and has its amount, Mana type and who blanks in the crafter.
	/// </summary>
	[Fact]
	public void StolenStarsWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Stolen Stars" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "}\n{", "}{" ) );
		Assert.Contains( "{BEG}Steal 4 Light Mana from target enemy.{END}", card.Description );
		var steal = ChaosSpells.Rules.BlockRegistry.Get( "OP_StealMana" );
		Assert.NotNull( steal );
		foreach ( var key in new[] { "Amount", "Mana", "Who" } )
			Assert.Contains( steal.Params, p => p.Key == key );
	}

	/// <summary>
	/// A Pact with The Lady of Death (Niduus 2026-12-11, game v0.8.324): the new "send from your Deck / other Deck"
	/// block writes its one-sentence text, and the every-3-rounds wait prints only in the limit line.
	/// </summary>
	[Fact]
	public void LadyOfDeathWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "A Pact with The Lady of Death" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: true ).Replace( "}\n{", "}{" ) );
		Assert.Contains( "once every 3 of your rounds.{END}", card.Description );
		var send = ChaosSpells.Rules.BlockRegistry.Get( "OP_SendFromAnyDeckToAbyss" );
		Assert.NotNull( send );
		foreach ( var key in new[] { "Amount", "From", "Unlike", "IfMastery", "Additional", "Optional" } )
			Assert.Contains( send.Params, p => p.Key == key );
	}

	/// <summary>
	/// Last Wishes from Beyond (Niduus 2026-12-11, game v0.8.325): the reveal COST, the shared-name draw (copies of the
	/// revealed card left out) and the shared-name lock write the card's text, and the new blanks are in the crafter.
	/// </summary>
	[Fact]
	public void LastWishesFromBeyondWritesItsText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Last Wishes from Beyond" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ).Replace( "}\n{", "}{" ) );
		Assert.Contains( "You can only activate this card once per turn, and only once every 6 of your rounds.", card.Description );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_CostRevealFromHand" ) );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_SelectAndDraw" ).Params, p => p.Key == "SharesRevealed" );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_LockToNamesThisTurn" ).Params, p => p.Key == "OfRevealed" );
	}

	/// <summary>
	/// Side Deck drawing (Niduus 2026-12-22, game v0.8.396): Beckon on the Spawns, Call from Below, Kindred Summons and
	/// Umbral Wellspring write their card text, and the new blocks and blanks are in the crafter.
	/// </summary>
	/// <summary>
	/// Nyxara the Maledictus rewrite (Niduus 2026-12-23, game v0.8.403): Assault 1 in the keyword line, the "or 1 Select boon"
	/// tribute, the "card with that card's name" draw, one place for both Combat bonuses and the Twin Knight Abyss call
	/// write her text, and the new keyword, block and blanks are in the crafter.
	/// </summary>
	[Fact]
	public void NyxaraTheMaledictusWritesHerText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Nyxara the Maledictus" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations && e.Section != EffectSection.Option ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ).Replace( "}\n{", "}{" ) );
		Assert.Equal( "Assault 1", CsCardCrafter.Core.Text.KeywordLine.Phrase( card, "Assault" ) );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_Assault" ) );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_VoidSelfOrFromAbyss" ) );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_TributeCard" ).Params, p => p.Key == "OrBoon" );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_SelectAndDraw" ).Params, p => p.Key == "NameOfYours" );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_EvadeCastFrom" ).Params, p => p.Key == "AndName" );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_IfCardInAbyss" ).Params, p => p.Key == "Also" );
	}

	/// <summary>
	/// Yharim the Fallen rework (Niduus 2026-12-24, game v0.8.404): Guard 850 in the keyword line, the "Always." effect
	/// ("While this card is on the Battlefield, when a "Nyxara" card ...") and the Twin Knight Abyss call write his text.
	/// His Combat line keeps its typed "Mastery damage".
	/// </summary>
	[Fact]
	public void YharimTheFallenWritesHisText()
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == "Yharim the Fallen" );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations && e.Section is not (EffectSection.Option or EffectSection.Combat) ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( "Guard 850", CsCardCrafter.Core.Text.KeywordLine.Phrase( card, "Guard" ) );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_TakeLeaveInstead" ) );
		var always = card.Effects.First( e => e.Always.Any( o => o.Op == "OP_TakeLeaveInstead" ) );
		Assert.StartsWith( "While this card is on the Battlefield, when a \"Nyxara\" card you control would leave the field", CsCardCrafter.Core.Text.EffectWriter.Write( card, always ) );
	}

	/// <summary>
	/// The generic Side Deck cards (game v0.8.402): Glimpse, the Oath task "Cast cards that share a Mastery", the "Cast or
	/// activated" gate, the Fusion or Darkness Enhanced Cast answer and the Darkness-eluding Elude Cast write their text.
	/// </summary>
	[Theory]
	[InlineData( "Veiled Glimpse" )]
	[InlineData( "Egg of the Lower Deep" )]
	[InlineData( "Hollow Courier" )]
	[InlineData( "Oath of the Hollow Gate" )]
	[InlineData( "Lantern of the Lower Deep" )]
	[InlineData( "Answer from Beneath" )]
	public void GlimpseCardsWriteTheirText( string name )
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == name );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations && e.Section != EffectSection.Option ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ).Replace( "}\n{", "}{" ) );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_Glimpse" ) );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_OnlyIfCastOrActivated" ) );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_QuickCastResponse" ).Params, p => p.Key == "Casts" );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_EludeCastChosen" ).Params, p => p.Key == "Eludes" );
	}

	[Theory]
	[InlineData( "Spawn of Fire" )]
	[InlineData( "Spawn of Death" )]
	[InlineData( "Call from Below" )]
	[InlineData( "Kindred Summons" )]
	[InlineData( "Umbral Wellspring" )]
	public void SideDeckDrawingCardsWriteTheirText( string name )
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == name );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ).Replace( "}\n{", "}{" ) );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_Beckon" ) );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_NextDrawFromSideDeck" ) );
		Assert.NotNull( ChaosSpells.Rules.BlockRegistry.Get( "OP_WhenYouGainMana" ) );
		Assert.Contains( ChaosSpells.Rules.BlockRegistry.Get( "OP_SelectAndDraw" ).Params, p => p.Key == "ListsRevealed" );
	}

	/// <summary>
	/// Name families share a name (Niduus 2026-12-11, game v0.8.326): the leading word or one-word stem several card
	/// names start with ("Tri-", "Conver", "Tempest") counts, quoted anywhere or not; articles and Masteries don't.
	/// </summary>
	[Fact]
	public void NameFamiliesShareAName()
	{
		var cards = Game.LoadCards().Select( c => c.Card ).ToList();
		var before = ChaosSpells.Rules.FusionRecipe.HostPool;
		ChaosSpells.Rules.FusionRecipe.HostPool = () => cards;
		try { Check(); } finally { ChaosSpells.Rules.FusionRecipe.HostPool = before; }
		void Check()
		{
		CardDefinition Named( string name ) => cards.First( c => c.Name == name );
		Assert.Contains( "Tri-", ChaosSpells.Rules.SharedNames.Families );
		Assert.Contains( "Conver", ChaosSpells.Rules.SharedNames.Families );
		Assert.DoesNotContain( "The", ChaosSpells.Rules.SharedNames.Families );
		Assert.True( ChaosSpells.Rules.SharedNames.Share( Named( "Converblade" ), Named( "Converaura" ) ) );
		Assert.True( ChaosSpells.Rules.SharedNames.Share( Named( "Tri-Fire Trap" ), Named( "Tri-Ice Blade" ) ) );
		Assert.False( ChaosSpells.Rules.SharedNames.Share( Named( "Tri-Fire Trap" ), Named( "Converaura" ) ) );
		}
	}

	/// <summary>
	/// The gap cards (Niduus 2026-12-09, game v0.8.316): every line is written from its blocks, the Mastery Quick Casts
	/// lead with their gate ("If your Mastery is Ice: When ..., you can reveal this card ..."), and the new blocks are general.
	/// </summary>
	[Theory]
	[InlineData( "Glacial Reflex" )]
	[InlineData( "Backdraft" )]
	[InlineData( "Static Snap" )]
	[InlineData( "Ward of Old Songs" )]
	[InlineData( "Second Bloom" )]
	[InlineData( "Grave Toll" )]
	[InlineData( "Coin of Spite" )]
	[InlineData( "Wail of Misdirection" )]
	[InlineData( "Blood Price" )]
	[InlineData( "Meltwater" )]
	[InlineData( "Lore of Plenty" )]
	[InlineData( "Harvest Rite" )]
	[InlineData( "Loaded Die" )]
	[InlineData( "Blood Money" )]
	[InlineData( "Verdant Covenant" )]
	[InlineData( "Rootwell Guardian" )]
	[InlineData( "Squire of the Long Road" )]
	[InlineData( "Banneret of the Last Watch" )]
	public void GapCardsWriteTheirText( string name )
	{
		var card = Game.LoadCards().Select( c => c.Card ).First( c => c.Name == name );
		foreach ( var effect in card.Effects.Where( e => e.HasOperations && e.Section != ChaosSpells.Cards.EffectSection.Option ) )
			Assert.Equal( effect.Text, CsCardCrafter.Core.Text.EffectWriter.Write( card, effect ) );
		Assert.Equal( card.Description.Replace( "\r\n", "\n" ).Replace( "}\n{", "}{" ), CsCardCrafter.Core.Text.CardWriter.Description( card, keepTyped: false ).Replace( "}\n{", "}{" ) );
		if ( card.IsQuickCast )
			Assert.Contains( $"If your Mastery is {card.Mastery}: When ", card.Description );
	}

	/// <summary>The gap cards' new block wording is general (game v0.8.316).</summary>
	[Fact]
	public void GapBlocksWriteGeneralText()
	{
		string Of( string op, params (string Key, string Value)[] p )
		{
			var block = new OperationBlock { Op = op };
			foreach ( var (k, v) in p ) block.Params[k] = v;
			return CsCardCrafter.Core.Text.OracleText.Of( block );
		}
		Assert.Equal( "Give that enemy one Storm Damage Overtime (2 rounds) equal to half of the damage you took", Of( "OP_OverTimeFromTaken", ("Mastery", "Storm"), ("Rounds", "2"), ("Divide", "2"), ("Who", "that enemy") ) );
		Assert.Equal( "You gain 3 Light Mana for each Shield tributed (at most 9)", Of( "OP_GainManaPer", ("Each", "3"), ("Per", "that many"), ("What", "Shield tributed"), ("Max", "9") ) );
		Assert.Contains( "for each Heal Overtime they have", Of( "OP_HealPerHealOverTime", ("Amount", "100"), ("Who", "allies") ) );
		Assert.Equal( "While this card is on your field or in your Abyss, it counts as 3 \"Yharon\" cards", Of( "OP_CountsAsMany", ("Count", "3"), ("Name", "Yharon") ) );
		Assert.Contains( "Freeze that card for 2 rounds", Of( "OP_Freeze", ("Which", "that card"), ("Rounds", "2") ) );
		Assert.Contains( "Tribute up to 2 of your Blades", Of( "OP_TributeBoons", ("Count", "2"), ("Kind", "Blade"), ("Words", "tribute"), ("UpTo", "true") ) );
		Assert.Contains( "When an enemy gains a Blade", Of( "OP_QuickCastResponse", ("Window", "BladeGained") ) );
		Assert.Contains( ChaosSpells.Rules.Who.ThatEnemy, ChaosSpells.Rules.Who.All );
	}
}
