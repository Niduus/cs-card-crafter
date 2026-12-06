// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.Json;
using CsCardCrafter.Core.Cards;
using CsCardCrafter.Core.Text;
// Usage: WriteCheck [--keep] "Card name" ...
//   prints what the writer would write; --keep fills only empty effect texts with the writer's, keeps the typed ones,
//   rebuilds the Description from them and saves the card the way the crafter saves it.
var game = GameFolder.Find( "/home/user/cs-card-crafter" );
var keep = args.Contains( "--keep" );
var outp = new Dictionary<string, object>();
foreach ( var gc in game.LoadCards().Where( c => args.Contains( c.Card.Name ) ) )
{
	var card = gc.Card;
	if ( keep )
	{
		foreach ( var e in card.Effects.Where( e => string.IsNullOrWhiteSpace( e.Text ) && (e.HasOperations || e.Section == ChaosSpells.Cards.EffectSection.Combat) ) )
			e.Text = EffectWriter.Write( card, e );
		card.Description = CardWriter.Description( card, keepTyped: true );
		// The Tower side, forged from the PvP card as the crafter does (unless it was edited by hand).
		if ( card.Tower is not { Edited: true } )
		{
			card.Tower = null;
			card.Tower = ChaosSpells.Cards.TowerForge.Fork( card );
		}
		File.WriteAllText( gc.Path, CardFile.Write( card ) );
		Console.WriteLine( "===== " + card.Name + "\n" + card.Description );
		continue;
	}
	var texts = card.Effects.Select( e => e.HasOperations ? EffectWriter.Write( card, e ) : e.Text ).ToList();
	for ( var i = 0; i < card.Effects.Count; i++ ) card.Effects[i].Text = texts[i];
	var desc = CardWriter.Description( card, keepTyped: true );
	outp[gc.Path] = new { texts, desc };
	Console.WriteLine( "===== " + card.Name + "\n" + desc );
}
File.WriteAllText( "/tmp/cardgen/texts.json", JsonSerializer.Serialize( outp ) );
