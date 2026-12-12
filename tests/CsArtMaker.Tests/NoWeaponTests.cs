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

	[Fact]
	public void FaceFixKeepsOnlyTheFace()
	{
		var sheet = new CharacterSheet
		{
			Id = "nyx", Name = "Nyxara",
			Look = "young woman knight, long silver hair with teal tips, crimson red eyes, confident smirk, black steel armour with lime-green crackle veins, dome pauldrons, violet greatsword",
			Refs = new() { new CharacterRef { File = "full.png", Shows = "Nyxara full body" }, new CharacterRef { File = "face.png", Shows = "Nyxara portrait, face and collar", UseAsReference = false } },
			Locks = new() { new DesignLock { Part = "armour", Keep = "matte black armour" }, new DesignLock { Part = "face", Keep = "mature face, sly smirk" } },
		};
		Assert.True( Directions.IsFaceFix( "her face as on her portrait" ) );
		Assert.False( Directions.IsFaceFix( "her sword up close" ) );
		var face = Directions.FaceOnly( sheet );
		Assert.Contains( "crimson red eyes", face.Look );
		Assert.Contains( "silver hair", face.Look );
		Assert.DoesNotContain( "armour", face.Look );
		Assert.DoesNotContain( "greatsword", face.Look );
		Assert.Single( face.Refs );
		Assert.True( face.Refs[0].UseAsReference );
		Assert.True( face.RefStrength >= 0.9 );
		Assert.DoesNotContain( face.Locks, l => l.Part == "armour" );
		Assert.Contains( face.Locks, l => l.Part == "face" );
		Assert.Contains( Directions.FaceAvoid, face.Never );
	}
}
