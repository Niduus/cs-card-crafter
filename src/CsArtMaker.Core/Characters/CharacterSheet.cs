// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.RegularExpressions;
using CsArtMaker.Prompting;

namespace CsArtMaker.Characters;

/// <summary>A reference picture of a character (a crop of their card art, or an approved result).</summary>
public sealed class CharacterRef
{
	/// <summary>File name inside the character's refs folder.</summary>
	public string File { get; set; } = "";
	/// <summary>What this picture shows, e.g. "full body, sword drawn" or "the sword up close".</summary>
	public string Shows { get; set; } = "";
	/// <summary>Used as a look-alike reference when this character is in a picture.</summary>
	public bool UseAsReference { get; set; } = true;
}

/// <summary>
/// One piece of a character's design for the design sheet: an armour piece, a weapon part, a body feature or a
/// fabric/pattern detail, with short notes ("Hemispherical dome", "Maledictus curse veins").
/// </summary>
public sealed class DesignPart
{
	public string Name { get; set; } = "";
	/// <summary>armour, weapon, body or detail. Weapon parts go in the weapon column of the sheet.</summary>
	public string Group { get; set; } = "armour";
	public List<string> Notes { get; set; } = new();
	/// <summary>Optional: the reference picture showing it (its file name, "ref:N", or words from its Shows).</summary>
	public string Picture { get; set; } = "";
}

/// <summary>
/// A design lock: one part of the character (eyes, hair, armour, scales...) held to exactly how it looks, with the
/// drifts it must never show ("amber eyes", "purple armour"). Every picture of them gets it, strongly weighted.
/// </summary>
public sealed class DesignLock
{
	/// <summary>eyes, hair, armour, scales, wings, horns, cape, skin, or any part name.</summary>
	public string Part { get; set; } = "";
	/// <summary>How it must look, in engine words, e.g. "vivid crimson red eyes with detailed irises".</summary>
	public string Keep { get; set; } = "";
	/// <summary>What it drifts into and must never be, e.g. "amber eyes", "spiked pauldrons".</summary>
	public List<string> Avoid { get; set; } = new();
	/// <summary>Made by the app from the sheet's look (not typed in); a typed lock for the same part replaces it.</summary>
	public bool Auto { get; set; }
}

/// <summary>A named colour of the character's palette.</summary>
public sealed class Swatch
{
	public string Name { get; set; } = "";
	/// <summary>#RRGGBB</summary>
	public string Hex { get; set; } = "";
}

/// <summary>A part of a card's art to keep as a reference, e.g. the character's body or their sword up close.</summary>
public sealed class CardCrop
{
	/// <summary>The card's name.</summary>
	public string Card { get; set; } = "";
	/// <summary>"x,y,w,h" in the card art's own pixels; empty = the whole picture.</summary>
	public string Box { get; set; } = "";
	public string Shows { get; set; } = "";
	public bool UseAsReference { get; set; } = true;
}

/// <summary>
/// Everything the Art Maker knows about one of our characters. Every generation that names the character reads
/// this first, and every correction ("Sin's horns curve back") is added as a Note so it is never repeated.
/// Only our own art goes in as references.
/// </summary>
public sealed class CharacterSheet
{
	public string Id { get; set; } = "";
	public string Name { get; set; } = "";
	/// <summary>Other names this character goes by in a description (short names, older card names).</summary>
	public List<string> Aliases { get; set; } = new();
	/// <summary>Card names that show this character.</summary>
	public List<string> Cards { get; set; } = new();
	public string Mastery { get; set; } = "";
	/// <summary>Who they are, for people (not sent to the engine).</summary>
	public string About { get; set; } = "";
	/// <summary>Their look in engine words: body, colours, clothing, weapon.</summary>
	public string Look { get; set; } = "";
	/// <summary>Things every picture of them must have.</summary>
	public List<string> Must { get; set; } = new();
	/// <summary>Things a picture of them must never have (sent as "avoid").</summary>
	public List<string> Never { get; set; } = new();
	/// <summary>Corrections and wishes over time, newest last.</summary>
	public List<Note> Notes { get; set; } = new();
	public List<CharacterRef> Refs { get; set; } = new();
	/// <summary>Parts of the character's card art to add as references the first time the game folder is found.</summary>
	public List<CardCrop> CardCrops { get; set; } = new();
	/// <summary>How strongly references pull the result toward their look (0.4 loose .. 0.9 strict).</summary>
	public double RefStrength { get; set; } = 0.6;
	/// <summary>A trained add-on for this character (LoRA), when one exists.</summary>
	public string Lora { get; set; } = "";
	public double LoraWeight { get; set; } = 0.8;
	/// <summary>
	/// For fusion or Inspired forms: the characters this one combines (e.g. The All-Inspiring Nyxara = Nyxara the
	/// Maledictus + Yharon). Their LoRAs help when this form has none of its own.
	/// </summary>
	public List<string> Combines { get; set; } = new();
	/// <summary>The word the LoRA was trained on (e.g. "csnyxara"); added to prompts whenever the LoRA is used.</summary>
	public string LoraTrigger { get; set; } = "";
	/// <summary>Design sheet: every armour piece, weapon part and detail with notes (see DesignSheet).</summary>
	public List<DesignPart> Parts { get; set; } = new();
	public List<Swatch> Palette { get; set; } = new();
	/// <summary>Design locks typed in for this character (the app adds automatic ones from the look; see DesignLocks).</summary>
	public List<DesignLock> Locks { get; set; } = new();
	/// <summary>For one picture only (set by Directions): their weapon is not in it, so none of its colours or glow are either.</summary>
	[System.Text.Json.Serialization.JsonIgnore]
	public bool WeaponHidden { get; set; }
	/// <summary>Design status shown on the sheet: Draft or Approved.</summary>
	public string Status { get; set; } = "Draft";
	public DateTime Updated { get; set; } = DateTime.Now;

	public static string Slug( string name ) =>
		Regex.Replace( (name ?? "").ToLowerInvariant(), "[^a-z0-9]+", "-" ).Trim( '-' );
}
