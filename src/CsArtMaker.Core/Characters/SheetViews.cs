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

	/// <summary>Sheet style instead of the house style: a clean render, no scenery or effects.</summary>
	public const string Style = "clean character design sheet render, highly detailed, sharp focus, best quality";

	/// <summary>What sheet pictures must never have.</summary>
	public const string Avoid = "(scenery, landscape, background props, rain, smoke, mist, magic effects, action pose, dynamic pose:1.3), " +
		"monochrome, greyscale, black and white, desaturated, busy background, multiple people, multiple characters, cropped head, cropped feet, " +
		"blurry, lowres, deformed, bad anatomy, bad hands, extra fingers, extra limbs, poorly drawn face, duplicate, " +
		"(missing legs, missing leg, one leg, missing arm, amputee, fused legs, extra legs, extra arms:1.35), " +
		"(watermark, signature, text, letters, logo, username:1.4)";

	/// <summary>Body turnaround views (no weapon; their design-sheet picture leads).</summary>
	static readonly Dictionary<string, string> BodyViews = new() { ["front"] = "front view", ["back"] = "back view", ["side"] = "side view" };

	/// <summary>
	/// The sheet as one view should use it. Body views drop the weapon (Directions, so its colours and glow go too)
	/// and, when the character has a design-sheet picture of that view, use it as the only reference.
	/// </summary>
	/// <summary>True for the full-body turnaround views (front, back, side), which get a standing pose guide.</summary>
	public static bool IsBody( string viewId ) => BodyViews.ContainsKey( viewId ?? "" );

	public static CharacterSheet ForView( CharacterSheet sheet, string viewId, out CharacterRef viewRef )
	{
		viewRef = null;
		if ( !BodyViews.TryGetValue( viewId ?? "", out var words ) )
			return sheet;
		var copy = CsArtMaker.Prompting.Directions.Apply( sheet, new CsArtMaker.Prompting.Changes { NoWeapon = true } );
		viewRef = copy.Refs.FirstOrDefault( r => (r.Shows ?? "").ToLowerInvariant().Contains( words ) );
		if ( viewRef is not null )
			foreach ( var r in copy.Refs )
				r.UseAsReference = ReferenceEquals( r, viewRef );
		return copy;
	}

	public const string Backdrop = "character reference sheet, true to the original colors, full color, plain neutral mid grey studio background, even soft lighting, centred, no scenery";

	public static SheetView Get( string id ) =>
		All.FirstOrDefault( v => v.Id.Equals( id, StringComparison.OrdinalIgnoreCase ) || v.Name.Equals( id, StringComparison.OrdinalIgnoreCase ) );
}
