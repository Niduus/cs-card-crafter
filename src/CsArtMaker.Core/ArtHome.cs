// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CsArtMaker;

/// <summary>
/// The Art Maker's own folder (default: "CS Art Maker" in the user's home). Everything lives here: the engine,
/// the models, every image made, the character sheets and the style rules. Both the window app and the Claude
/// helper (CSArtMakerMcp.exe) use the same folder, so whatever one makes the other sees.
/// </summary>
public sealed class ArtHome
{
	public string Root { get; }

	public ArtHome( string root )
	{
		Root = Path.GetFullPath( root );
		foreach ( var dir in new[] { Engine, Models, Outputs, Characters, Inputs, Backups } )
			Directory.CreateDirectory( dir );
	}

	public string Engine => Path.Combine( Root, "engine" );
	public string Models => Path.Combine( Root, "models" );
	public string Outputs => Path.Combine( Root, "outputs" );
	public string Characters => Path.Combine( Root, "characters" );
	/// <summary>Masks, guides and crops made for a job; kept so every result can be traced back and repeated.</summary>
	public string Inputs => Path.Combine( Root, "inputs" );
	/// <summary>Card art replaced by "Use as card art" is copied here first.</summary>
	public string Backups => Path.Combine( Root, "backups" );
	public string Jobs => Path.Combine( Root, "jobs" );
	public string SettingsFile => Path.Combine( Root, "settings.json" );
	public string StyleRulesFile => Path.Combine( Root, "style-rules.json" );
	public string LogFile => Path.Combine( Root, "art-maker.log" );

	public string ModelPath( string relative ) => Path.Combine( Models, relative.Replace( '/', Path.DirectorySeparatorChar ) );

	public static string DefaultRoot => Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.UserProfile ), "CS Art Maker" );

	/// <summary>Where the app keeps the pointer to the chosen Art Maker folder (so the helper finds it too).</summary>
	static string PointerFile => Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.ApplicationData ), "CSArtMaker", "home.txt" );

	/// <summary>The folder in use: CSARTMAKER_HOME, else the one the app last chose, else the default.</summary>
	public static ArtHome Open()
	{
		var env = Environment.GetEnvironmentVariable( "CSARTMAKER_HOME" );
		if ( !string.IsNullOrWhiteSpace( env ) )
			return new ArtHome( env );
		try
		{
			if ( File.Exists( PointerFile ) )
			{
				var saved = File.ReadAllText( PointerFile ).Trim();
				if ( saved.Length > 0 )
					return new ArtHome( saved );
			}
		}
		catch ( Exception )
		{
			// Fall back to the default folder.
		}
		return new ArtHome( DefaultRoot );
	}

	public static void Remember( string root )
	{
		Directory.CreateDirectory( Path.GetDirectoryName( PointerFile )! );
		File.WriteAllText( PointerFile, Path.GetFullPath( root ) );
	}

	public void Log( string line )
	{
		try
		{
			File.AppendAllText( LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}" );
		}
		catch ( Exception )
		{
			// Logging never stops the work.
		}
	}

	public static readonly JsonSerializerOptions Json = new()
	{
		WriteIndented = true,
		PropertyNameCaseInsensitive = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		Converters = { new JsonStringEnumConverter() },
	};

	public static T ReadJson<T>( string path ) where T : new()
	{
		try
		{
			return File.Exists( path ) ? JsonSerializer.Deserialize<T>( File.ReadAllText( path ), Json ) ?? new T() : new T();
		}
		catch ( Exception )
		{
			return new T();
		}
	}

	/// <summary>Writes through a temp file so a crash mid-write never leaves half a file.</summary>
	public static void WriteJson<T>( string path, T value )
	{
		Directory.CreateDirectory( Path.GetDirectoryName( path )! );
		var temp = path + ".tmp";
		File.WriteAllText( temp, JsonSerializer.Serialize( value, Json ) );
		File.Move( temp, path, true );
	}
}

/// <summary>What the Art Maker remembers: the game folder, engine choices and default quality.</summary>
public sealed class ArtSettings
{
	/// <summary>The s&amp;box game folder (the one holding chaos_spells.sbproj). Empty = find it automatically.</summary>
	public string GameFolder { get; set; } = "";
	/// <summary>"auto" lets the engine pick (your graphics card); "vulkan0" forces it; "cpu" for testing only.</summary>
	public string Backend { get; set; } = "auto";
	/// <summary>Limit on graphics memory the engine may use, in GB (0 = no limit).</summary>
	public double MaxVramGb { get; set; } = 0;
	/// <summary>Keep the PC usable while painting: graphics memory kept free for Windows, lower priority, spare CPU cores.</summary>
	public bool KeepResponsive { get; set; } = true;
	/// <summary>With KeepResponsive: GB of graphics memory left free for Windows and other apps.</summary>
	public double ReserveVramGb { get; set; } = 1.0;
	/// <summary>Engine release in use (a stable-diffusion.cpp release tag).</summary>
	public string EngineTag { get; set; } = "";
	/// <summary>Seconds one image took on this PC the last time (shown as an estimate).</summary>
	public double LastSecondsPerImage { get; set; } = 0;
	/// <summary>How pictures are painted and finished (Settings tab). High detail by default.</summary>
	public QualitySettings Quality { get; set; } = QualitySettings.Preset( QualitySettings.HighDetail );

	/// <summary>App limits the user turned off (Limits ids, e.g. "text" when the text finder false-flags).</summary>
	public List<string> LimitsOff { get; set; } = new();

	public static ArtSettings Load( ArtHome home )
	{
		var s = ArtHome.ReadJson<ArtSettings>( home.SettingsFile );
		CsArtMaker.Prompting.Limits.Off = (s.LimitsOff ?? new()).ToHashSet();
		return s;
	}

	public void Save( ArtHome home )
	{
		ArtHome.WriteJson( home.SettingsFile, this );
		CsArtMaker.Prompting.Limits.Off = (LimitsOff ?? new()).ToHashSet();
	}
}
