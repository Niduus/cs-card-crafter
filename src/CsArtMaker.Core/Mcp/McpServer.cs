// Copyright (c) 2026 Niduus. All rights reserved.
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CsArtMaker.Mcp;

/// <summary>
/// A Model Context Protocol server over stdin/stdout (one JSON message per line), so the Claude desktop app
/// can use the Art Maker's tools. Requests are answered as they finish; long tools do not block others.
/// </summary>
public sealed class McpServer
{
	readonly ArtTools _tools;
	readonly TextWriter _out;
	readonly SemaphoreSlim _write = new( 1, 1 );
	readonly string _version;

	public McpServer( ArtTools tools, TextWriter output, string version )
	{
		_tools = tools;
		_out = output;
		_version = version;
	}

	public async Task Run( TextReader input, CancellationToken cancel )
	{
		var running = new List<Task>();
		string line;
		while ( !cancel.IsCancellationRequested && (line = await input.ReadLineAsync( cancel )) is not null )
		{
			if ( string.IsNullOrWhiteSpace( line ) )
				continue;
			running.RemoveAll( t => t.IsCompleted );
			var message = line;
			running.Add( Task.Run( () => Handle( message ), CancellationToken.None ) );
		}
		await Task.WhenAll( running );
	}

	public async Task Handle( string line )
	{
		JsonObject msg;
		try
		{
			msg = JsonNode.Parse( line ) as JsonObject;
		}
		catch ( JsonException )
		{
			await Send( new JsonObject { ["jsonrpc"] = "2.0", ["id"] = null, ["error"] = new JsonObject { ["code"] = -32700, ["message"] = "Parse error" } } );
			return;
		}
		if ( msg is null )
			return;
		var id = msg["id"]?.DeepClone();
		var method = msg["method"]?.GetValue<string>() ?? "";
		if ( id is null )
			return; // A notification (initialized, cancelled...): nothing to answer.

		try
		{
			JsonNode result = method switch
			{
				"initialize" => new JsonObject
				{
					["protocolVersion"] = msg["params"]?["protocolVersion"]?.GetValue<string>() ?? "2025-06-18",
					["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
					["serverInfo"] = new JsonObject { ["name"] = "cs-art-maker", ["version"] = _version },
					["instructions"] = ArtTools.Instructions,
				},
				"ping" => new JsonObject(),
				"tools/list" => new JsonObject { ["tools"] = _tools.List() },
				"tools/call" => await Call( msg["params"] as JsonObject ),
				_ => null,
			};
			if ( result is null )
				await Send( new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Method not found: " + method } } );
			else
				await Send( new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result } );
		}
		catch ( Exception e )
		{
			await Send( new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = -32603, ["message"] = e.Message } } );
		}
	}

	async Task<JsonNode> Call( JsonObject p )
	{
		var name = p?["name"]?.GetValue<string>() ?? "";
		var reply = await _tools.Call( name, p?["arguments"] as JsonObject );
		var content = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = reply.Text.ToString().TrimEnd() } };
		foreach ( var (bytes, mime) in reply.Images )
			content.Add( new JsonObject { ["type"] = "image", ["data"] = Convert.ToBase64String( bytes ), ["mimeType"] = mime } );
		return new JsonObject { ["content"] = content, ["isError"] = reply.IsError };
	}

	async Task Send( JsonObject message )
	{
		var text = message.ToJsonString();
		await _write.WaitAsync();
		try
		{
			await _out.WriteLineAsync( text );
			await _out.FlushAsync();
		}
		finally
		{
			_write.Release();
		}
	}
}
