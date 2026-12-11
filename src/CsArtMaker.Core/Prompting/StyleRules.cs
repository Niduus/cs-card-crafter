// Copyright (c) 2026 Niduus. All rights reserved.
namespace CsArtMaker.Prompting;

/// <summary>One correction or wish, kept so it is never lost: who said it, when, and the words it adds.</summary>
public sealed class Note
{
	public DateTime When { get; set; } = DateTime.Now;
	/// <summary>"Niduus", "Claude", ...</summary>
	public string From { get; set; } = "";
	public string Text { get; set; } = "";
	/// <summary>Words added to every prompt this note applies to (may be empty).</summary>
	public string AddWords { get; set; } = "";
	/// <summary>Words added to the "avoid" prompt (may be empty).</summary>
	public string AvoidWords { get; set; } = "";
	/// <summary>False once a note is replaced by a newer one; kept for history.</summary>
	public bool Active { get; set; } = true;
}

/// <summary>Rules for every picture (not tied to a character), e.g. "never put text in the art".</summary>
public sealed class StyleRules
{
	public List<Note> Notes { get; set; } = new();

	public static StyleRules Load( ArtHome home ) => ArtHome.ReadJson<StyleRules>( home.StyleRulesFile );
	public void Save( ArtHome home ) => ArtHome.WriteJson( home.StyleRulesFile, this );
}
