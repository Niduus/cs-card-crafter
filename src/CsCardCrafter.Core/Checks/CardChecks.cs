// Copyright (c) 2026 Niduus. All rights reserved.
using ChaosSpells.Cards;
using ChaosSpells.Rules;
using CsCardCrafter.Core.Cards;

namespace CsCardCrafter.Core.Checks;

public enum CheckLevel { Problem, Warning }

public sealed record CheckResult( CheckLevel Level, string Message );

/// <summary>
/// What the crafter warns about before a card goes into the game: the deck rules (Spirit points, copy limits), the face
/// (art, name, costs) and effects whose blocks the game doesn't know.
/// </summary>
public static class CardChecks
{
	/// <summary>Most copies of any one card a deck may hold (Niduus 2026-11-28); the game's DeckRules.MaxCopiesCap.</summary>
	public const int MaxCopiesCap = 3;

	/// <summary>Typed-text slips against the house wording, each with what to write instead (wording pass, 2026-12-03).</summary>
	static readonly (string Pattern, string Advice)[] HouseWording =
	{
		( @"Overtime[^.;]{0,40}? for \d+ rounds", "Write an Overtime's length in brackets: \"one 200 Fire Damage Overtime (3 rounds)\", or \"(4 rounds, +40 each round)\"." ),
		( @"\b[Hh]eals?\b[^.;]{0,30}?\b(\d+|X)\s*HP\b", "Heals print only their value: \"Allies heal 400\", not \"heal 400 HP\" (HP is for paying or losing)." ),
		( @"\b[Yy]ou may\b", "Write \"you can\" for an optional step, not \"you may\"." ),
		( @"\b[Oo]nce per (turn|round|Conflict|conflict),", "Once-per limits go in the end note (\"You can only activate this card's Hand effect once per turn.\"), not in front of the effect." ),
		( @"(^|\{BEG\}|[:;.]\s)1 target\b", "When the pick opens the clause, write \"Target 1 ...\" (\"Target 1 Frozen card you control; it Thaws\")." ),
		( @"\bGive 1 (-?\?|\d)", "A count right before a value is a word: \"Give one ? Trap\", \"give one 400 Shield\"." ),
		( @"You can Void this card from your Abyss", "Abyss effects lead with where they work: \"While this card is in your Abyss, you can Void this card: ...\"." ),
		( @":(?:</color></b>)?[ \t]+[a-z]", "Start the word after a colon with a capital: \"When this card Thaws: Give ...\", \"...: You gain 2 Mends\"." ),
		// Niduus 2027-01-01: keyword counts print alone, "Sturdy 1", never "Sturdy 1 Usage".
		( @"\b(Sturdy|Rooted|Tethered|Sanctified) \d+ Usages?\b", "Keyword counts print alone: \"Sturdy 1\", \"Sanctified 2\" (no \"Usage\")." ),
	};

	public static List<CheckResult> Run( CardDefinition card, GameFolder game = null )
	{
		var results = new List<CheckResult>();
		void Problem( string m ) => results.Add( new( CheckLevel.Problem, m ) );
		void Warn( string m ) => results.Add( new( CheckLevel.Warning, m ) );

		if ( string.IsNullOrWhiteSpace( card.Name ) )
			Problem( "The card has no name." );
		if ( card.Types.Count == 0 )
			Problem( "Pick a card type." );
		if ( card.IsDev )
			Warn( "Dev cards never reach play (decks and random deals skip them)." );
		if ( card.IsTutorial )
			Warn( "Tutorial cards only appear in the game's tutorial lessons (never in the Deck Editor, decks or normal duels)." );
		if ( card.Costs.Count > 3 )
			Problem( "The card face shows at most 3 costs." );
		foreach ( var cost in card.Costs.Where( c => string.IsNullOrWhiteSpace( c.Amount ) ) )
			Warn( $"A {CardParts.CostOf( cost ).Label} cost has no amount. Write 0 for a free card (0 still shows on the face)." );
		if ( card.IsSpirit && !int.TryParse( card.SpiritLimit, out _ ) )
			Problem( "Write the Spirit points as a number, 0 to 6 (write 0 for a free Spirit card; 0 still shows on the face)." );
		else if ( card.IsSpirit && card.SpiritPoints > 6 )
			Problem( "A Spirit card can cost at most 6 Spirit points (a Spirit Deck holds at most 6 cards and 6 points)." );
		if ( card.IsSpirit && !card.IsToken && card.SpiritUses < 2 )
			Warn( "Spirit cards have 2 or more Spirit activations (Niduus 2026-12-10); set Spirit uses to 2 or more. The face shows them on the Spirit activations icon." );
		if ( card.IsSpirit && card.MaxCopies != 1 )
			Warn( "Spirit Decks take 1 copy of each Spirit card; set the copy limit to 1." );
		if ( card.MaxCopies > MaxCopiesCap )
			Problem( $"A deck holds at most {MaxCopiesCap} copies of any card; set the copy limit to {MaxCopiesCap} or less." );
		if ( card.MaxCopies < 1 && !card.IsToken && !card.IsSpirit )
			Warn( $"No copy limit: the game treats it as {MaxCopiesCap}. Set 1 to {MaxCopiesCap}." );
		if ( card.HasType( "Damage" ) && string.IsNullOrWhiteSpace( card.Combat ) )
			Warn( "Damage cards deal damage in Combat; give it a Combat value." );
		// RULE (Niduus 2026-12-11): every Quick Cast card wears the Quick Cast background; the game picks it by type.
		if ( card.IsQuickCast && !card.IsToken && card.StoredBackground != CardDefinition.QuickCastBackground )
			Warn( "Quick Cast cards use the Quick Cast background (Niduus 2026-12-11). The face already shows it; saving writes it to the card file." );
		if ( card.Effects.Count( e => e.Section == EffectSection.Combat ) > 1 )
			Warn( "The card has more than one Combat effect; printed cards have one Combat line." );

		if ( string.IsNullOrWhiteSpace( card.Artwork ) )
			Warn( "No artwork yet." );
		else if ( game is not null && game.Resolve( card.Artwork ) is null && !System.IO.File.Exists( card.Artwork ) )
			Warn( $"The artwork {card.Artwork} isn't in the game folder." );

		for ( var i = 0; i < card.Effects.Count; i++ )
		{
			var effect = card.Effects[i];
			foreach ( var slot in Enum.GetValues<EffectSlot>() )
				foreach ( var op in effect.GetSlot( slot ) )
				{
					var block = BlockRegistry.Get( op.Op );
					if ( block is null )
						Problem( $"Effect {i + 1}: the game has no block called {op.Op}." );
					// Spellscript: a script with mistakes does nothing in the game, so say so here.
					if ( block?.Params.FirstOrDefault( p => p.Kind == ParamKind.Script ) is { } script )
					{
						var code = block.Value( op, script.Key );
						var mistakes = block.Slot == EffectSlot.If ? Spellscript.CheckCondition( code ) : Spellscript.Check( code );
						foreach ( var mistake in mistakes )
							Problem( $"Effect {i + 1}, {block.Name}: {mistake}." );
						if ( string.IsNullOrWhiteSpace( block.Value( op, "Says" ) ) )
							Warn( $"Effect {i + 1}, {block.Name}: write its Card text, the words the card prints for what the script does." );
					}
					else if ( block.Slot != slot && !(block.Slot == EffectSlot.Then && slot == EffectSlot.If) && !(block.Slot == EffectSlot.If && slot == EffectSlot.Then) )
						Warn( $"Effect {i + 1}: \"{block.Name}\" is a {block.Slot.ToString().ToUpperInvariant()} block but sits in {slot.ToString().ToUpperInvariant()}." );
				}
			if ( effect.Section is not (EffectSection.Flavor or EffectSection.ImportantTag or EffectSection.Considered or EffectSection.FusionMaterial)
				&& !effect.HasOperations && effect.Section != EffectSection.Combat )
				Warn( $"Effect {i + 1} ({effect.Section}) has text but no blocks, so it won't do anything in a duel yet." );
		}

		// The quote goes at the very top of the card (Niduus 2026-11-30).
		if ( card.Effects.FindIndex( e => e.Section == EffectSection.Flavor ) is > 0 )
			Warn( "The quote should be the first effect: it prints at the very top of the card." );
		if ( System.Text.RegularExpressions.Regex.Matches( card.Description ?? "", @"\{BEG\}(.*?)\{END\}", System.Text.RegularExpressions.RegexOptions.Singleline )
			.Select( m => m.Groups[1].Value.Trim() ).ToList() is { Count: > 1 } paragraphs && paragraphs.Skip( 1 ).Any( p => p.StartsWith( "<i>", StringComparison.OrdinalIgnoreCase ) ) )
			Warn( "The card's quote is printed below its effects: it goes at the very top of the card." );

		// A "Choose one" option or Coin Flip branch runs the Option effect printed the same way.
		var branches = card.Effects.SelectMany( e => e.Then ).Where( op => op.Op is "OP_Choice" or "OP_CallCoinFlip" )
			// "Joined" is a words-only blank ("A or B" in one line), not an option.
			.SelectMany( op => op.Params.Where( p => p.Key != "Joined" ).Select( p => p.Value ) ).Where( t => !string.IsNullOrWhiteSpace( t ) ).Select( t => t.Trim() ).ToList();
		foreach ( var branch in branches.Where( t => !card.Effects.Any( e => e.Section == EffectSection.Option && (e.Text ?? "").Trim() == t ) ) )
			Problem( $"The option \"{branch}\" has no Option effect with that text, so picking it does nothing. Add an Option effect and give it the blocks." );
		foreach ( var option in card.Effects.Where( e => e.Section == EffectSection.Option && !branches.Contains( (e.Text ?? "").Trim() ) ) )
			Warn( $"The Option effect \"{option.Text}\" isn't an option of any Choose one or Coin Flip on the card (its text must match the option exactly)." );

		// Niduus 2026-11-03: a card only says when once per turn, round or Conflict applies, never that it doesn't.
		if ( System.Text.RegularExpressions.Regex.IsMatch( (card.Description ?? "") + " " + string.Join( " ", card.Effects.Select( e => e.Text ) ),
			@"\((not|no) (once|1|one) per (turn|round|conflict)\)", System.Text.RegularExpressions.RegexOptions.IgnoreCase ) )
			Warn( "Leave out \"(Not once per turn)\": cards only say when once per turn, round or Conflict applies." );
		// Niduus 2026-12-02: "Opponent" is legacy wording; cards say Enemy / Enemies (the game prints it so anyway).
		if ( System.Text.RegularExpressions.Regex.IsMatch( (card.Description ?? "") + " " + string.Join( " ", card.Effects.Select( e => e.Text ) ),
			@"\bopponents?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase ) )
			Warn( "\"Opponent\" is legacy wording: write Enemy or Enemies (the game already prints it that way)." );
		// House wording (wording pass, 2026-12-03): the forms every card uses, so a typed text reads like the rest.
		var all = (card.Description ?? "") + " " + string.Join( " ", card.Effects.Select( e => e.Text ) );
		foreach ( var (pattern, advice) in HouseWording )
			if ( System.Text.RegularExpressions.Regex.IsMatch( all, pattern ) && !(pattern.Contains( " Usages?" )
				&& !new[] { "Sturdy", "Rooted", "Tethered", "Sanctified" }.All( k => CsCardCrafter.Core.Text.KeywordLine.CountOnly( card, k ) )) )
				Warn( advice );
		// Niduus 2026-11-23: "When this card arrives" is a Battlefield effect (Battlefield is a child of Field).
		foreach ( var (effect, i) in card.Effects.Select( (e, i) => (e, i) ) )
			if ( effect.When.Any( op => op.Op == "OP_WhenArrives" ) && effect.Section != EffectSection.Battlefield )
				Warn( $"Effect {i + 1}: \"When this card arrives\" works only on the Battlefield; set its section to Battlefield (it is {effect.Section})." );
		if ( card.Effects.Any( e => e.Section == EffectSection.ImportantTag && e.If.Count > 0 && !CsCardCrafter.Core.Text.EffectWriter.IsInnate( e ) ) )
			Warn( "An innate condition holds IF blocks only; move its other blocks to an effect of their own." );
		if ( card.Keywords.Any( k => CardKeywords.Name( k ) is null ) )
			Warn( "Unknown keyword: " + string.Join( ", ", card.Keywords.Where( k => CardKeywords.Name( k ) is null ) ) + "." );
		return results;
	}
}
