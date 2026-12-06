// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.Json;
using ChaosSpells.Cards;
using CsCardCrafter.Core.Cards;
using Xunit;

namespace CsCardCrafter.Tests;

/// <summary>The Tower tab's ground (game v0.8.173): every card's Tower side, as the game forged it.</summary>
public class TowerTests
{
	static readonly GameFolder Game = GameFolder.Find() ?? throw new InvalidOperationException( "The chaos_spells_sbox submodule is missing: git submodule update --init" );

	/// <summary>Forging a card again gives the Tower side the game stored for it, so "Forge from the PvP card" agrees with the game.</summary>
	[Fact]
	public void ForgedSidesMatchTheGame()
	{
		var differ = new List<string>();
		foreach ( var (card, path) in Game.LoadCards().Select( c => (c.Card, c.Path) ) )
		{
			if ( card.IsDev || card.Tower is { Edited: true } )
				continue;
			var stored = JsonSerializer.Serialize( card.Tower, CardFile.Json );
			card.Tower = null;
			var forged = JsonSerializer.Serialize( TowerForge.Fork( card ), CardFile.Json );
			if ( stored != forged )
				differ.Add( Path.GetFileName( path ) );
		}
		Assert.True( differ.Count == 0, "Forged differently: " + string.Join( ", ", differ.Take( 10 ) ) );
	}

	[Fact]
	public void SpiritCardsAreBannedInTheTower()
	{
		var spirits = Game.LoadCards().Select( c => c.Card ).Where( c => c.IsSpirit && !c.IsDev ).ToList();
		Assert.NotEmpty( spirits );
		Assert.All( spirits, s => Assert.True( s.TowerBanned, s.Name ) );
	}

	[Fact]
	public void TowerVersionsLookLikeTheSameCard()
	{
		foreach ( var card in Game.LoadCards().Select( c => c.Card ).Where( c => c.Tower is not null ) )
		{
			var tower = card.TowerVersion();
			Assert.Equal( card.Name, tower.Name );
			Assert.Equal( card.Artwork, tower.Artwork );
			Assert.Equal( card.Mastery, tower.Mastery );
			Assert.True( tower.IsTowerVersion );
		}
	}
}
