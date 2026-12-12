// Copyright (c) 2026 Niduus. All rights reserved.
namespace CsArtMaker.Characters;

/// <summary>One kind of character-sheet picture: a turnaround view or a close-up.</summary>
public sealed record SheetView( string Id, string Name, string Shape, string Words );

/// <summary>
/// Character sheet pictures: quick, plain-background views of one character (front, back, side, face, weapon,
/// outfit) used as references so later scenes stay on-model. They skip finishing, so one takes about a minute.
/// </summary>
public static class SheetViews
{
	public static readonly IReadOnlyList<SheetView> All = new[]
	{
		new SheetView( "front", "Full body, front", "portrait", "full body, standing, facing the viewer, arms slightly away from the body, whole figure from head to feet visible" ),
		new SheetView( "back", "Full body, back", "portrait", "full body, standing, seen from behind, back view, whole figure from head to feet visible" ),
		new SheetView( "side", "Full body, side", "portrait", "full body, standing, side view, profile, whole figure from head to feet visible" ),
		new SheetView( "face", "Face close-up", "square", "head and shoulders portrait, face close-up, detailed eyes and face" ),
		new SheetView( "weapon", "Weapon close-up", "wide", "close-up of their weapon held in hand, detailed weapon design, hilt and blade fully visible" ),
		new SheetView( "outfit", "Outfit and armour detail", "square", "close-up of the outfit and armour, upper body, detailed materials, engraving and trim" ),
	};

	public const string Backdrop = "character reference sheet, true to the original colors, full color, plain neutral mid grey studio background, even soft lighting, centred, no scenery";

	public static SheetView Get( string id ) =>
		All.FirstOrDefault( v => v.Id.Equals( id, StringComparison.OrdinalIgnoreCase ) || v.Name.Equals( id, StringComparison.OrdinalIgnoreCase ) );
}
