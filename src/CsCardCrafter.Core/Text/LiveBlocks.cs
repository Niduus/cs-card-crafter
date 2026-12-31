// Copyright (c) 2026 Niduus. All rights reserved.
using ChaosSpells.Rules;

namespace CsCardCrafter.Core.Text;

/// <summary>
/// Which blocks show a live number in a duel (game v0.8.429, Niduus 2026-12-31: "so the outgoing number is
/// displayed"): those that override <see cref="Block.Outcome"/>. Cards made from them get the gold pill and the
/// "Right now" line without any code.
/// </summary>
public static class LiveBlocks
{
	public static bool Shows( Block block ) =>
		block is not null && block.GetType().GetMethod( nameof( Block.Outcome ) )?.DeclaringType != typeof( Block );
}
