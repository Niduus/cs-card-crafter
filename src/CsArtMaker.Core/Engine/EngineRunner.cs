// Copyright (c) 2026 Niduus. All rights reserved.
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using CsArtMaker.Setup;

namespace CsArtMaker.Engine;

/// <summary>What the engine is doing right now.</summary>
public readonly record struct EngineProgress( string Stage, int Step, int Steps, int Image, int Images, string Line );

/// <summary>
/// Runs sd-cli.exe on a written script. Only one run uses the graphics card at a time, across the window app and
/// the Claude helper (a lock file in the Art Maker folder), because two at once would run out of graphics memory.
/// </summary>
public static partial class EngineRunner
{
	[GeneratedRegex( @"(\d+)\s*/\s*(\d+)" )]
	private static partial Regex StepPattern();

	public sealed record Result( bool Ok, List<string> Images, string Log, TimeSpan Took );

	public static async Task<Result> Run( ArtHome home, GenerateJob job, string jobFolder, IProgress<EngineProgress> progress, CancellationToken cancel )
	{
		if ( !EngineSetup.IsInstalled( home ) )
			throw new InvalidOperationException( "The engine is not installed yet (Setup tab)." );
		var missing = DglWriter.Missing( job, home );
		if ( missing.Count > 0 )
			throw new InvalidOperationException( "Missing models: " + string.Join( ", ", missing.Select( m => m.Name ) ) + " (Setup tab)." );

		Directory.CreateDirectory( jobFolder );
		job.OutputPattern = Path.Combine( jobFolder, "%03d.png" );
		var script = Path.Combine( jobFolder, "job.dgl" );
		File.WriteAllText( script, DglWriter.Write( job, home ) );

		var settings = ArtSettings.Load( home );
		var args = new List<string> { "-M", "dgl", "--script", script };
		if ( !string.IsNullOrWhiteSpace( settings.Backend ) && settings.Backend != "auto" )
			args.AddRange( new[] { "--backend", settings.Backend } );

		using var gpu = await GpuLock.Take( home, progress, cancel );
		var started = DateTime.UtcNow;
		var log = new StringBuilder();
		var images = job.Seeds.Count;
		var image = 0;
		var lastStep = -1;

		var info = new ProcessStartInfo( EngineSetup.CliPath( home ) )
		{
			WorkingDirectory = jobFolder,
			RedirectStandardError = true,
			RedirectStandardOutput = true,
			UseShellExecute = false,
			CreateNoWindow = true,
		};
		foreach ( var a in args )
			info.ArgumentList.Add( a );

		using var process = new Process { StartInfo = info, EnableRaisingEvents = true };
		void OnLine( string line )
		{
			if ( line is null )
				return;
			lock ( log )
				log.AppendLine( line );
			var stage = line.Contains( "load", StringComparison.OrdinalIgnoreCase ) ? "Loading models"
				: line.Contains( "decod", StringComparison.OrdinalIgnoreCase ) ? "Finishing image"
				: "Painting";
			var m = StepPattern().Match( line );
			if ( m.Success && line.Contains( '|' ) )
			{
				var step = int.Parse( m.Groups[1].Value );
				var steps = int.Parse( m.Groups[2].Value );
				if ( step < lastStep )
					image = Math.Min( image + 1, images - 1 );
				lastStep = step;
				progress?.Report( new EngineProgress( "Painting", step, steps, image + 1, images, line ) );
			}
			else
			{
				progress?.Report( new EngineProgress( stage, 0, 0, image + 1, images, line ) );
			}
		}
		process.OutputDataReceived += ( _, e ) => OnLine( e.Data );
		process.ErrorDataReceived += ( _, e ) => OnLine( e.Data );
		process.Start();
		process.BeginOutputReadLine();
		process.BeginErrorReadLine();
		using ( cancel.Register( () => { try { process.Kill( true ); } catch ( Exception ) { } } ) )
			await process.WaitForExitAsync( CancellationToken.None );
		cancel.ThrowIfCancellationRequested();

		var took = DateTime.UtcNow - started;
		var made = Enumerable.Range( 0, images ).Select( i => Path.Combine( jobFolder, $"{i:000}.png" ) ).Where( File.Exists ).ToList();
		var text = log.ToString();
		File.WriteAllText( Path.Combine( jobFolder, "engine.log" ), text );
		var ok = process.ExitCode == 0 && made.Count == images;
		home.Log( $"engine exit {process.ExitCode}, {made.Count}/{images} images, {took.TotalSeconds:0}s, {jobFolder}" );
		if ( ok && images > 0 )
		{
			settings = ArtSettings.Load( home );
			settings.LastSecondsPerImage = took.TotalSeconds / images;
			settings.Save( home );
		}
		return new Result( ok, made, text, took );
	}

	/// <summary>The last lines of an engine log, for error messages.</summary>
	public static string Tail( string log, int lines = 12 ) =>
		string.Join( Environment.NewLine, log.Split( '\n' ).Select( l => l.TrimEnd() ).Where( l => l.Length > 0 ).TakeLast( lines ) );
}

/// <summary>A lock file that lets one engine run use the graphics card at a time.</summary>
public sealed class GpuLock : IDisposable
{
	readonly FileStream _file;
	GpuLock( FileStream file ) => _file = file;

	public static async Task<GpuLock> Take( ArtHome home, IProgress<EngineProgress> progress, CancellationToken cancel )
	{
		var path = Path.Combine( home.Root, "gpu.lock" );
		var told = false;
		while ( true )
		{
			cancel.ThrowIfCancellationRequested();
			try
			{
				return new GpuLock( new FileStream( path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose ) );
			}
			catch ( IOException )
			{
				if ( !told )
				{
					progress?.Report( new EngineProgress( "Waiting for the other job to finish", 0, 0, 0, 0, "" ) );
					told = true;
				}
				await Task.Delay( 1000, cancel );
			}
		}
	}

	public void Dispose() => _file.Dispose();
}
