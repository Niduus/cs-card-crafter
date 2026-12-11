// Copyright (c) 2026 Niduus. All rights reserved.
using System.IO.Compression;
using System.Text.Json;

namespace CsArtMaker.Setup;

/// <summary>
/// Installs the image engine: stable-diffusion.cpp's Windows Vulkan build (sd-cli.exe). Vulkan runs on AMD cards
/// the newer AMD tools dropped (like the RX 580), through the normal graphics driver, with no Python.
/// The engine changes fast, so the Art Maker asks for the release its scripts were written and checked against.
/// </summary>
public static class EngineSetup
{
	public const string Repo = "leejet/stable-diffusion.cpp";
	/// <summary>The engine commit the Art Maker's scripts were checked against (release tag "master-NNNN-9e2415c").</summary>
	public const string PinnedCommit = "9e2415c";
	const string AssetMarker = "bin-win-vulkan-x64";

	public static string CliPath( ArtHome home ) => Path.Combine( home.Engine, OperatingSystem.IsWindows() ? "sd-cli.exe" : "sd-cli" );

	public static bool IsInstalled( ArtHome home ) => File.Exists( CliPath( home ) );

	public sealed record Release( string Tag, string AssetName, string Url, long Size, bool Pinned );

	/// <summary>Finds the pinned release on GitHub, else the newest Vulkan build (with Pinned = false).</summary>
	public static async Task<Release> FindRelease( CancellationToken cancel )
	{
		Release newest = null;
		for ( var page = 1; page <= 10; page++ )
		{
			var json = await Downloader.Client.GetStringAsync( $"https://api.github.com/repos/{Repo}/releases?per_page=50&page={page}", cancel );
			using var doc = JsonDocument.Parse( json );
			if ( doc.RootElement.GetArrayLength() == 0 )
				break;
			foreach ( var release in doc.RootElement.EnumerateArray() )
			{
				var tag = release.GetProperty( "tag_name" ).GetString() ?? "";
				foreach ( var asset in release.GetProperty( "assets" ).EnumerateArray() )
				{
					var name = asset.GetProperty( "name" ).GetString() ?? "";
					if ( !name.Contains( AssetMarker, StringComparison.OrdinalIgnoreCase ) || !name.EndsWith( ".zip", StringComparison.OrdinalIgnoreCase ) )
						continue;
					var found = new Release( tag, name, asset.GetProperty( "browser_download_url" ).GetString(), asset.GetProperty( "size" ).GetInt64(), tag.EndsWith( PinnedCommit ) );
					if ( found.Pinned )
						return found;
					newest ??= found;
				}
			}
		}
		return newest ?? throw new IOException( "No Windows Vulkan build was found on the engine's release page." );
	}

	/// <summary>Downloads and unpacks the engine into the engine folder (replacing an older one).</summary>
	public static async Task<Release> Install( ArtHome home, IProgress<DownloadProgress> progress, CancellationToken cancel )
	{
		var release = await FindRelease( cancel );
		var zip = Path.Combine( home.Engine, "..", "engine-download.zip" );
		await Downloader.Download( new[] { release.Url }, zip, "Engine", progress, cancel );

		var staging = home.Engine + ".new";
		if ( Directory.Exists( staging ) )
			Directory.Delete( staging, true );
		ZipFile.ExtractToDirectory( zip, staging );

		// Some builds put the files in a sub folder; flatten to the folder that holds sd-cli.exe.
		var cli = Directory.GetFiles( staging, "sd-cli*.exe", SearchOption.AllDirectories ).FirstOrDefault()
			?? throw new IOException( "The engine download has no sd-cli.exe in it." );
		var binDir = Path.GetDirectoryName( cli )!;

		if ( Directory.Exists( home.Engine ) )
			Directory.Delete( home.Engine, true );
		Directory.Move( binDir, home.Engine );
		if ( Directory.Exists( staging ) )
			Directory.Delete( staging, true );
		File.Delete( zip );
		File.WriteAllText( Path.Combine( home.Engine, "release.txt" ), release.Tag );
		return release;
	}

	public static string InstalledTag( ArtHome home )
	{
		var file = Path.Combine( home.Engine, "release.txt" );
		return File.Exists( file ) ? File.ReadAllText( file ).Trim() : "";
	}
}
