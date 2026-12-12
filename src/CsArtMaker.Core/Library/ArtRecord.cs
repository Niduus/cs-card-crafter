// Copyright (c) 2026 Niduus. All rights reserved.
namespace CsArtMaker.Library;

/// <summary>
/// One picture the Art Maker made, with everything needed to understand or repeat it: the description,
/// the exact engine prompts, the seed, the characters and references used, and what it was made from.
/// Saved as a .json next to the .png.
/// </summary>
public sealed class ArtRecord
{
	public string Id { get; set; } = "";
	public DateTime Created { get; set; } = DateTime.Now;
	/// <summary>create, vary, fix, finish, import.</summary>
	public string Kind { get; set; } = "create";
	/// <summary>The picture this one was made from (fix, vary, finish).</summary>
	public string Parent { get; set; } = "";
	/// <summary>Who asked: "Niduus" in the window, "Claude" through the helper.</summary>
	public string By { get; set; } = "";
	/// <summary>The plain description as written.</summary>
	public string Description { get; set; } = "";
	public string Mastery { get; set; } = "";
	public List<string> Characters { get; set; } = new();
	public string Prompt { get; set; } = "";
	public string NegativePrompt { get; set; } = "";
	public long Seed { get; set; }
	public int Width { get; set; }
	public int Height { get; set; }
	public int Steps { get; set; }
	public double Cfg { get; set; }
	public bool Draft { get; set; }
	public double Strength { get; set; }
	public string Guide { get; set; } = "";
	public List<string> References { get; set; } = new();
	/// <summary>For a fix: the area repainted (x,y w x h).</summary>
	public string Area { get; set; } = "";
	public double Seconds { get; set; }
	public bool Favourite { get; set; }
	/// <summary>Free notes, e.g. what is wrong with it.</summary>
	public string Note { get; set; } = "";
	/// <summary>For a cut-in: the video file (the .png is its poster frame).</summary>
	public string Video { get; set; } = "";
	/// <summary>Card names this picture was set as art for.</summary>
	public List<string> UsedOn { get; set; } = new();
}
