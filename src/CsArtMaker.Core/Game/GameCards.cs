// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.Json;
using System.Text.RegularExpressions;
using CsArtMaker.Imaging;
using SkiaSharp;

namespace CsArtMaker.Game;

/// <summary>What the Art Maker reads from a card file: enough to find its art and describe it.</summary>
public sealed record GameCard( string File, string Name, string Mastery, string Artwork, string Description, string Collection )
{
	public override string ToString() => Name;
}

/// <summary>
/// Reads the game's cards (Assets/cards/**/*.cscard) and sets a card's art. Only the card's "Artwork" line is
/// changed, so the card file is otherwise byte-for-byte the same; the old art is backed up first.
/// </summary>
public sealed partial class GameCards
{
	public string Folder { get; }
	public GameCards( string folder ) => Folder = folder;

	public string Assets => Path.Combine( Folder, "Assets" );
	public string ArtFolder => Path.Combine( Assets, "cards", "art" );

	/// <summary>The game folder: the saved one, else the usual s&amp;box projects location.</summary>
	public static string Find( string saved )
	{
		var candidates = new List<string>();
		if ( !string.IsNullOrWhiteSpace( saved ) )
			candidates.Add( saved );
		var docs = Environment.GetFolderPath( Environment.SpecialFolder.MyDocuments );
		candidates.Add( Path.Combine( docs, "s&box projects", "chaos_spells" ) );
		candidates.Add( Path.Combine( docs, "s&box projects", "chaos_spells_sbox" ) );
		return candidates.FirstOrDefault( c => Directory.Exists( Path.Combine( c, "Assets", "cards" ) ) );
	}

	public List<GameCard> All()
	{
		var list = new List<GameCard>();
		var root = Path.Combine( Assets, "cards" );
		if ( !Directory.Exists( root ) )
			return list;
		foreach ( var file in Directory.EnumerateFiles( root, "*.cscard", SearchOption.AllDirectories ).Where( f => f.EndsWith( ".cscard", StringComparison.OrdinalIgnoreCase ) ) )
		{
			try
			{
				using var doc = JsonDocument.Parse( File.ReadAllText( file ) );
				var r = doc.RootElement;
				if ( r.TryGetProperty( "IsDev", out var dev ) && dev.ValueKind == JsonValueKind.True )
					continue;
				list.Add( new GameCard( file, Str( r, "Name" ), Str( r, "Mastery" ), Str( r, "Artwork" ), Str( r, "Description" ), Str( r, "Collection" ) ) );
			}
			catch ( Exception )
			{
				// A card that does not parse is skipped, never changed.
			}
		}
		return list.Where( c => c.Name.Length > 0 ).OrderBy( c => c.Name, StringComparer.OrdinalIgnoreCase ).ToList();
	}

	static string Str( JsonElement e, string name ) =>
		e.TryGetProperty( name, out var v ) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

	public GameCard Find( List<GameCard> all, string name ) =>
		all.FirstOrDefault( c => c.Name.Equals( name, StringComparison.OrdinalIgnoreCase ) )
		?? all.FirstOrDefault( c => Path.GetFileNameWithoutExtension( c.File ).Equals( name, StringComparison.OrdinalIgnoreCase ) )
		?? all.FirstOrDefault( c => c.Name.Contains( name, StringComparison.OrdinalIgnoreCase ) );

	/// <summary>The full path of a card's current art, or null.</summary>
	public string ArtPath( GameCard card )
	{
		if ( string.IsNullOrWhiteSpace( card?.Artwork ) )
			return null;
		var path = Path.Combine( Assets, card.Artwork.Replace( '/', Path.DirectorySeparatorChar ) );
		return File.Exists( path ) ? path : null;
	}

	[GeneratedRegex( "(\"Artwork\"\\s*:\\s*)\"(?:[^\"\\\\]|\\\\.)*\"" )]
	private static partial Regex ArtworkLine();

	/// <summary>
	/// Saves the picture as the card's art (cropped to the art window already by the caller) and points the card
	/// at it. Returns the art path relative to Assets ("cards/art/&lt;name&gt;.png").
	/// </summary>
	public string SetArt( GameCard card, SKBitmap picture, string backupFolder )
	{
		Directory.CreateDirectory( ArtFolder );
		var slug = Regex.Replace( Path.GetFileNameWithoutExtension( card.File ).ToLowerInvariant(), "[^a-z0-9_]+", "_" );
		var relative = $"cards/art/{slug}.png";
		var target = Path.Combine( ArtFolder, slug + ".png" );

		// Back up whatever is there now (the old art file, and the card file).
		var stamp = DateTime.Now.ToString( "yyyyMMdd-HHmmss" );
		Directory.CreateDirectory( backupFolder );
		var old = ArtPath( card );
		if ( old is not null )
			File.Copy( old, Path.Combine( backupFolder, $"{slug}-{stamp}{Path.GetExtension( old )}" ), true );
		if ( File.Exists( target ) && !string.Equals( Path.GetFullPath( target ), old is null ? null : Path.GetFullPath( old ), StringComparison.OrdinalIgnoreCase ) )
			File.Copy( target, Path.Combine( backupFolder, $"{slug}-{stamp}-same-name.png" ), true );
		File.Copy( card.File, Path.Combine( backupFolder, $"{slug}-{stamp}.cscard" ), true );

		Pictures.SavePng( picture, target );

		var text = File.ReadAllText( card.File );
		var json = JsonSerializer.Serialize( relative );
		var updated = ArtworkLine().IsMatch( text )
			? ArtworkLine().Replace( text, m => m.Groups[1].Value + json, 1 )
			: text;
		if ( updated != text )
			File.WriteAllText( card.File, updated );
		return relative;
	}
}
