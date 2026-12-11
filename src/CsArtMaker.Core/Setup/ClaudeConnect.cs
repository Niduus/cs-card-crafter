// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CsArtMaker.Setup;

/// <summary>
/// Adds the Art Maker's Claude helper to the Claude desktop app's config (mcpServers "cs-art"), so Claude can
/// create and fix art on this PC. The old config is backed up first and every other server is kept as it was.
/// </summary>
public static class ClaudeConnect
{
	public const string ServerName = "cs-art";

	public static string ConfigPath => Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.ApplicationData ), "Claude", "claude_desktop_config.json" );

	/// <summary>True when the config already starts this helper exe.</summary>
	public static bool IsConnected( string helperExe, string configPath = null )
	{
		configPath ??= ConfigPath;
		try
		{
			if ( !File.Exists( configPath ) )
				return false;
			var root = JsonNode.Parse( File.ReadAllText( configPath ) ) as JsonObject;
			var command = root?["mcpServers"]?[ServerName]?["command"]?.GetValue<string>();
			return command is not null && string.Equals( Path.GetFullPath( command ), Path.GetFullPath( helperExe ), StringComparison.OrdinalIgnoreCase );
		}
		catch ( Exception )
		{
			return false;
		}
	}

	/// <summary>Writes the helper into the config. Returns the backup file, or null when there was no config yet.</summary>
	public static string Connect( string helperExe, string artHome, string configPath = null )
	{
		configPath ??= ConfigPath;
		JsonObject root = null;
		string backup = null;
		if ( File.Exists( configPath ) )
		{
			var text = File.ReadAllText( configPath );
			backup = configPath + $".backup-{DateTime.Now:yyyyMMdd-HHmmss}";
			File.Copy( configPath, backup, true );
			if ( !string.IsNullOrWhiteSpace( text ) )
			{
				root = JsonNode.Parse( text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true } ) as JsonObject
					?? throw new InvalidOperationException( "The Claude config is not a JSON object; it was left alone." );
			}
		}
		root ??= new JsonObject();
		if ( root["mcpServers"] is not JsonObject servers )
		{
			servers = new JsonObject();
			root["mcpServers"] = servers;
		}
		servers[ServerName] = new JsonObject
		{
			["command"] = Path.GetFullPath( helperExe ),
			["args"] = new JsonArray(),
			["env"] = new JsonObject { ["CSARTMAKER_HOME"] = Path.GetFullPath( artHome ) },
		};
		Directory.CreateDirectory( Path.GetDirectoryName( configPath )! );
		var temp = configPath + ".tmp";
		File.WriteAllText( temp, root.ToJsonString( new JsonSerializerOptions { WriteIndented = true } ) );
		File.Move( temp, configPath, true );
		return backup;
	}
}
