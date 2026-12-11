// Copyright (c) 2026 Niduus. All rights reserved.
using System.Reflection;
using System.Text;
using CsArtMaker;
using CsArtMaker.Mcp;

// CS Art Maker's Claude helper: the Claude desktop app starts this and talks to it over stdin/stdout.
// Anything written to stdout must be protocol messages, so logs go to the Art Maker log file.
var home = ArtHome.Open();
home.Log( "helper started" );
var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString( 3 ) ?? "0";
var stdout = new StreamWriter( Console.OpenStandardOutput(), new UTF8Encoding( false ) ) { AutoFlush = false };
var stdin = new StreamReader( Console.OpenStandardInput(), new UTF8Encoding( false ) );
var server = new McpServer( new ArtTools( new Studio( home ) ), stdout, version );
try
{
	await server.Run( stdin, CancellationToken.None );
}
catch ( Exception e )
{
	home.Log( "helper stopped: " + e );
}
