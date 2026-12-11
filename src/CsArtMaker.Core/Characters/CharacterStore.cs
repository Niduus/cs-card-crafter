// Copyright (c) 2026 Niduus. All rights reserved.
using System.Reflection;
using System.Text.Json;
using CsArtMaker.Imaging;
using CsArtMaker.Prompting;

namespace CsArtMaker.Characters;

/// <summary>
/// The character sheets: characters/&lt;id&gt;/sheet.json plus a refs folder of pictures. Starter sheets ship with
/// the app and are added once; after that the files on disk are the truth (edits are never overwritten).
/// </summary>
public sealed class CharacterStore
{
	readonly ArtHome _home;
	public CharacterStore( ArtHome home ) => _home = home;

	string Folder( string id ) => Path.Combine( _home.Characters, id );
	string SheetFile( string id ) => Path.Combine( Folder( id ), "sheet.json" );
	public string RefsFolder( string id ) => Path.Combine( Folder( id ), "refs" );

	public List<CharacterSheet> All()
	{
		AddStarters();
		var list = new List<CharacterSheet>();
		foreach ( var dir in Directory.GetDirectories( _home.Characters ) )
		{
			var file = Path.Combine( dir, "sheet.json" );
			if ( !File.Exists( file ) )
				continue;
			var sheet = ArtHome.ReadJson<CharacterSheet>( file );
			if ( string.IsNullOrWhiteSpace( sheet.Id ) )
				sheet.Id = Path.GetFileName( dir );
			list.Add( sheet );
		}
		return list.OrderBy( c => c.Name, StringComparer.OrdinalIgnoreCase ).ToList();
	}

	/// <summary>By id, name or alias (any case).</summary>
	public CharacterSheet Find( string key )
	{
		if ( string.IsNullOrWhiteSpace( key ) )
			return null;
		var all = All();
		return all.FirstOrDefault( c => c.Id.Equals( key, StringComparison.OrdinalIgnoreCase ) )
			?? all.FirstOrDefault( c => c.Name.Equals( key, StringComparison.OrdinalIgnoreCase ) )
			?? all.FirstOrDefault( c => c.Aliases.Any( a => a.Equals( key, StringComparison.OrdinalIgnoreCase ) ) )
			?? all.FirstOrDefault( c => c.Id == CharacterSheet.Slug( key ) );
	}

	public void Save( CharacterSheet sheet )
	{
		if ( string.IsNullOrWhiteSpace( sheet.Id ) )
			sheet.Id = CharacterSheet.Slug( sheet.Name );
		if ( string.IsNullOrWhiteSpace( sheet.Id ) )
			throw new ArgumentException( "A character needs a name." );
		sheet.Updated = DateTime.Now;
		Directory.CreateDirectory( RefsFolder( sheet.Id ) );
		ArtHome.WriteJson( SheetFile( sheet.Id ), sheet );
	}

	public void AddNote( CharacterSheet sheet, Note note )
	{
		sheet.Notes.Add( note );
		Save( sheet );
	}

	/// <summary>Adds a reference picture (optionally a crop of it) to a character.</summary>
	public CharacterRef AddRef( CharacterSheet sheet, string sourcePicture, Box? crop, string shows, bool useAsReference = true )
	{
		using var source = Pictures.Load( sourcePicture );
		using var part = crop is Box box ? Pictures.Crop( source, box ) : source.Copy();
		// The look-alike reader works at 224 px; keep refs modest but sharp.
		using var fitted = Pictures.Fit( part, 768 );
		Directory.CreateDirectory( RefsFolder( sheet.Id ) );
		var name = $"{CharacterSheet.Slug( string.IsNullOrWhiteSpace( shows ) ? "ref" : shows )}-{DateTime.Now:yyyyMMdd-HHmmss}.png";
		Pictures.SavePng( fitted, Path.Combine( RefsFolder( sheet.Id ), name ) );
		var entry = new CharacterRef { File = name, Shows = shows ?? "", UseAsReference = useAsReference };
		sheet.Refs.Add( entry );
		Save( sheet );
		return entry;
	}

	public string RefPath( CharacterSheet sheet, CharacterRef r ) => Path.Combine( RefsFolder( sheet.Id ), r.File );

	/// <summary>The reference pictures to use for a character in a generation (existing files only).</summary>
	public List<string> ActiveRefs( CharacterSheet sheet ) =>
		sheet.Refs.Where( r => r.UseAsReference ).Select( r => RefPath( sheet, r ) ).Where( File.Exists ).ToList();

	/// <summary>Writes the starter sheets that ship with the app, once each (a marker file remembers which).</summary>
	void AddStarters()
	{
		var marker = Path.Combine( _home.Characters, ".starters" );
		var done = File.Exists( marker ) ? File.ReadAllLines( marker ).ToHashSet() : new HashSet<string>();
		var assembly = typeof( CharacterStore ).Assembly;
		var changed = false;
		foreach ( var resource in assembly.GetManifestResourceNames().Where( n => n.Contains( ".Characters.Seed." ) && n.EndsWith( ".json" ) ) )
		{
			using var stream = assembly.GetManifestResourceStream( resource )!;
			var sheet = JsonSerializer.Deserialize<CharacterSheet>( stream, ArtHome.Json );
			if ( sheet is null || string.IsNullOrWhiteSpace( sheet.Id ) || done.Contains( sheet.Id ) )
				continue;
			if ( !File.Exists( SheetFile( sheet.Id ) ) )
				Save( sheet );
			done.Add( sheet.Id );
			changed = true;
		}
		if ( changed )
			File.WriteAllLines( marker, done );
	}
}
