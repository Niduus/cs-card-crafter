// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.Json;

namespace CsArtMaker.Engine;

/// <summary>
/// Reads a LoRA file's tensor names (the safetensors header) to see which models it changes. The fast-draft (LCM)
/// LoRA only changes the painting model; applying it to the text reader makes the engine stop with "no matching
/// model weights".
/// </summary>
public static class LoraInfo
{
	/// <summary>True when the LoRA has text-encoder weights (or the file can't be read, to stay on the old path).</summary>
	public static bool HasTextEncoder( string path )
	{
		try
		{
			if ( !path.EndsWith( ".safetensors", StringComparison.OrdinalIgnoreCase ) || !File.Exists( path ) )
				return true;
			using var file = File.OpenRead( path );
			var lengthBytes = new byte[8];
			if ( file.Read( lengthBytes, 0, 8 ) != 8 )
				return true;
			var length = BitConverter.ToInt64( lengthBytes, 0 );
			if ( length <= 0 || length > 100_000_000 )
				return true;
			var header = new byte[length];
			file.ReadExactly( header );
			using var doc = JsonDocument.Parse( header );
			foreach ( var p in doc.RootElement.EnumerateObject() )
			{
				var n = p.Name;
				if ( n.StartsWith( "lora_te", StringComparison.OrdinalIgnoreCase ) || n.StartsWith( "text_encoder", StringComparison.OrdinalIgnoreCase )
					|| n.StartsWith( "te_", StringComparison.OrdinalIgnoreCase ) || n.Contains( "text_model", StringComparison.OrdinalIgnoreCase ) )
					return true;
			}
			return false;
		}
		catch ( Exception )
		{
			return true;
		}
	}
}
