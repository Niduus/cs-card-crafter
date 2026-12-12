// Copyright (c) 2026 Niduus. All rights reserved.
using CsArtMaker.Characters;
using CsArtMaker.Prompting;
using Xunit;

namespace CsArtMaker.Tests;

public class NoWeaponTests
{
	[Fact]
	public void UnaskedWeaponIsKeptOutStrongly()
	{
		var sheet = new CharacterSheet { Id = "nyx", Name = "Nyxara", Look = "black armour, long hair, violet greatsword" };
		var ch = Directions.Read( "Nyxara standing proudly, full body", new List<CharacterSheet> { sheet } )["nyx"];
		Assert.True( ch.NoWeapon );
		var copy = Directions.Apply( sheet, ch );
		Assert.Contains( Directions.NoWeaponAvoid, copy.Never );
		Assert.Contains( "(empty hands:1.2)", copy.Must );
		Assert.DoesNotContain( "greatsword", copy.Look );
	}
}
