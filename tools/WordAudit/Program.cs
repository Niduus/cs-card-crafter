// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.Json;
using CsCardCrafter.Core.Cards;
using CsCardCrafter.Core.Text;
// Dumps every playable card's stored text and what the writer would write, PvP and Tower sides.
// Run from the crafter folder: dotnet run --project tools/WordAudit -- out.json
var game = GameFolder.Find( Directory.GetCurrentDirectory() );
var outp = new List<object>();
foreach ( var gc in game.LoadCards() )
{
	var card = gc.Card;
	if ( !card.IsPlayable ) continue;
	string W( ChaosSpells.Cards.CardEffect e ) { try { return e.HasOperations ? EffectWriter.Write( card, e ) : null; } catch ( Exception ex ) { return "!!" + ex.Message; } }
	var eff = card.Effects.Select( e => new { sec = e.Section.ToString(), text = e.Text, written = W( e ) } ).ToList();
	object tower = null;
	if ( card.Tower is { } t )
		tower = new { desc = t.Description, edited = t.Edited, effects = t.Effects?.Select( e => new { sec = e.Section.ToString(), text = e.Text, written = W( e ) } ).ToList() };
	var checks = CsCardCrafter.Core.Checks.CardChecks.Run( card ).Select( r => r.Message ).ToList();
	outp.Add( new { path = gc.Path, name = card.Name, desc = card.Description, effects = eff, tower, checks } );
}
File.WriteAllText( args.Length > 0 ? args[0] : "/tmp/audit.json", JsonSerializer.Serialize( outp, new JsonSerializerOptions { WriteIndented = true } ) );
Console.WriteLine( outp.Count + " cards" );
