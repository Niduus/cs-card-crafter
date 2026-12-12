// Copyright (c) 2026 Niduus. All rights reserved.
namespace CsArtMaker.Prompting;

/// <summary>A Mastery's look: the words that give a picture that Mastery's colour and mood.</summary>
public sealed record MasteryStyle( string Name, string Words, string Avoid = "" );

/// <summary>
/// The house style of Chaos Spells card art (dark painted fantasy, one strong subject, smoky or stormy
/// backdrop, rich Mastery colour), plus a preset per Mastery. Tuned against the existing card art.
/// </summary>
public static class MasteryStyles
{
	public const string House =
		"dark fantasy trading card game illustration, digital painting, dramatic cinematic lighting, rich deep colors, " +
		"highly detailed, painterly, sharp focus, epic composition, atmospheric smoke and mist, masterpiece, best quality";

	public const string HouseAvoid =
		"(watermark, signature, artist name, text, letters, logo, username, copyright:1.4), words, frame, border, card frame, user interface, blurry, lowres, " +
		"jpeg artifacts, cropped, out of frame, deformed, disfigured, bad anatomy, bad hands, extra fingers, missing fingers, " +
		"fused fingers, too many fingers, extra limbs, extra arms, extra legs, missing legs, missing arms, one leg, amputee, mutated, poorly drawn face, duplicate, " +
		"cartoon, anime, 3d render, photo, plain background";

	/// <summary>The house avoid list without the text words (the "No text" limit turned off).</summary>
	public const string HouseAvoidNoText =
		"frame, border, card frame, user interface, blurry, lowres, " +
		"jpeg artifacts, cropped, out of frame, deformed, disfigured, bad anatomy, bad hands, extra fingers, missing fingers, " +
		"fused fingers, too many fingers, extra limbs, extra arms, extra legs, missing legs, missing arms, one leg, amputee, mutated, poorly drawn face, duplicate, " +
		"cartoon, anime, 3d render, photo, plain background";

	/// <summary>Eye-catching light and texture (the "Pop" setting); weighted by its strength.</summary>
	public static string Pop( double amount ) => amount <= 0 ? "" :
		$"(dramatic rim lighting, glowing energy veins and cracks, intricate surface texture, floating embers and sparks, " +
		$"crackling energy particles, luminous highlights, high contrast, vivid saturated colors:{1 + 0.3 * Math.Clamp( amount, 0, 1 ):0.##})";

	public static readonly IReadOnlyList<MasteryStyle> All = new[]
	{
		new MasteryStyle( "None", "" ),
		new MasteryStyle( "Ice", "frozen, icy blue and white palette, frost, glittering ice crystals, drifting snow, cold mist, glacial glow", "warm colors, fire" ),
		new MasteryStyle( "Fire", "blazing fire, molten orange and crimson palette, embers, roaring flames, magma, smoke, heat glow", "snow, ice, blue tones" ),
		new MasteryStyle( "Storm", "raging storm, crackling blue lightning, dark thunderclouds, driving rain, wind, electric glow" ),
		new MasteryStyle( "Myth", "mythical, ancient legend, glowing golden runes, mystic teal and gold palette, ethereal glow, ancient ruins" ),
		new MasteryStyle( "Life", "lush living nature, vibrant greens, glowing leaves, twisting vines, ancient trees, sunlight through foliage", "dead, decay" ),
		new MasteryStyle( "Death", "grim and deathly, bones, pale ghostly green and black palette, decay, gloom, dread", "bright cheerful colors" ),
		new MasteryStyle( "Balance", "perfect balance, black and white with gold accents, yin and yang symmetry, celestial scales, calm power" ),
		new MasteryStyle( "Shadow", "deep shadows, violet and black palette, creeping darkness, purple glow, shadowy smoke, sinister" ),
		new MasteryStyle( "Embraced", "eldritch madness, writhing tendrils, many eyes, sickly magenta and teal glow, cosmic horror, chaos" ),
		new MasteryStyle( "Spectre", "spectral, translucent ghostly spirits, neon blue glow, haunted misty forest, ethereal wisps" ),
		new MasteryStyle( "Crimson", "blood red palette, crimson mist, blood magic, dark red glow, gothic, vampiric" ),
		new MasteryStyle( "Light", "radiant holy light, golden and white palette, sun rays, divine glow, celestial" ),
		new MasteryStyle( "Darkness", "abyssal darkness, black void, faint violet glow, dread, shadows swallowing the light" ),
		new MasteryStyle( "Masterless", "neutral balanced palette, silver and pearl highlights, soft contrast" ),
	};

	/// <summary>The style by name; card data spells Light "Sun".</summary>
	public static MasteryStyle Get( string name )
	{
		if ( string.Equals( name, "Sun", StringComparison.OrdinalIgnoreCase ) )
			name = "Light";
		return All.FirstOrDefault( m => string.Equals( m.Name, name, StringComparison.OrdinalIgnoreCase ) ) ?? All[0];
	}
}
