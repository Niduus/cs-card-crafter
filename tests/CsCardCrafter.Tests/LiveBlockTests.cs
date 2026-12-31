// Copyright (c) 2026 Niduus. All rights reserved.
using ChaosSpells.Rules;
using CsCardCrafter.Core.Text;
using Xunit;

namespace CsCardCrafter.Tests;

/// <summary>Blocks that work their number out in a duel are marked in the crafter (game v0.8.429 live numbers).</summary>
public class LiveBlockTests
{
	[Fact]
	public void FarewellBlocksShowLiveNumbers()
	{
		Assert.True( LiveBlocks.Shows( BlockRegistry.Get( "OP_SacrificeHealth" ) ) );
		Assert.True( LiveBlocks.Shows( BlockRegistry.Get( "OP_OverTimeFromSacrifice" ) ) );
		Assert.False( LiveBlocks.Shows( BlockRegistry.Get( "OP_GainMend" ) ) );
		Assert.False( LiveBlocks.Shows( null ) );
	}
}
