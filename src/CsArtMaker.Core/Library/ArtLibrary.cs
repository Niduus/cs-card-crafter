// Copyright (c) 2026 Niduus. All rights reserved.
using CsArtMaker.Imaging;
using SkiaSharp;

namespace CsArtMaker.Library;

/// <summary>Every picture made, in outputs/&lt;date&gt;/&lt;id&gt;.png with its record beside it.</summary>
public sealed class ArtLibrary
{
	readonly ArtHome _home;
	public ArtLibrary( ArtHome home ) => _home = home;

	public static string NewId() => $"{DateTime.Now:yyyyMMdd-HHmmss}-{Random.Shared.Next( 0x1000, 0xFFFF ):x4}";

	public string PngPath( ArtRecord r ) => Path.Combine( _home.Outputs, r.Created.ToString( "yyyy-MM-dd" ), r.Id + ".png" );
	string JsonPath( ArtRecord r ) => Path.ChangeExtension( PngPath( r ), ".json" );

	/// <summary>Stores a picture file as a new record (the file is copied in).</summary>
	public ArtRecord Add( ArtRecord record, string pictureFile )
	{
		if ( string.IsNullOrWhiteSpace( record.Id ) )
			record.Id = NewId();
		var png = PngPath( record );
		Directory.CreateDirectory( Path.GetDirectoryName( png )! );
		File.Copy( pictureFile, png, true );
		if ( record.Width == 0 )
		{
			using var b = Pictures.Load( png );
			record.Width = b.Width;
			record.Height = b.Height;
		}
		Save( record );
		return record;
	}

	public ArtRecord Add( ArtRecord record, SKBitmap picture )
	{
		if ( string.IsNullOrWhiteSpace( record.Id ) )
			record.Id = NewId();
		record.Width = picture.Width;
		record.Height = picture.Height;
		Pictures.SavePng( picture, PngPath( record ) );
		Save( record );
		return record;
	}

	public void Save( ArtRecord record ) => ArtHome.WriteJson( JsonPath( record ), record );

	/// <summary>Newest first.</summary>
	public List<ArtRecord> List( int max = 200 )
	{
		if ( !Directory.Exists( _home.Outputs ) )
			return new();
		return Directory.GetDirectories( _home.Outputs )
			.OrderByDescending( d => d, StringComparer.Ordinal )
			.SelectMany( d => Directory.GetFiles( d, "*.json" ).OrderByDescending( f => f, StringComparer.Ordinal ) )
			.Take( max )
			.Select( f => ArtHome.ReadJson<ArtRecord>( f ) )
			.Where( r => !string.IsNullOrWhiteSpace( r.Id ) )
			.ToList();
	}

	/// <summary>By id, or by a picture path inside the outputs folder.</summary>
	public ArtRecord Get( string idOrPath )
	{
		if ( string.IsNullOrWhiteSpace( idOrPath ) )
			return null;
		var id = Path.GetFileNameWithoutExtension( idOrPath );
		if ( !Directory.Exists( _home.Outputs ) )
			return null;
		foreach ( var dir in Directory.GetDirectories( _home.Outputs ) )
		{
			var file = Path.Combine( dir, id + ".json" );
			if ( File.Exists( file ) )
				return ArtHome.ReadJson<ArtRecord>( file );
		}
		return null;
	}

	/// <summary>A picture path from an id, a library path or any picture file.</summary>
	public string Resolve( string idOrPath )
	{
		var r = Get( idOrPath );
		if ( r is not null && File.Exists( PngPath( r ) ) )
			return PngPath( r );
		if ( !string.IsNullOrWhiteSpace( idOrPath ) && File.Exists( idOrPath ) )
			return Path.GetFullPath( idOrPath );
		throw new FileNotFoundException( $"No picture called \"{idOrPath}\" in the library." );
	}
}
