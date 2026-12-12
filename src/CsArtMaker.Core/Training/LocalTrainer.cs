// Copyright (c) 2026 Niduus. All rights reserved.
using System.Diagnostics;
using System.Text.Json;
using System.IO.Compression;
using System.Text.RegularExpressions;
using CsArtMaker.Characters;
using CsArtMaker.Engine;
using CsArtMaker.Setup;

namespace CsArtMaker.Training;

/// <summary>
/// Trains character LoRAs on this PC. The picture engine (Vulkan) can't train, so training runs in Python with
/// PyTorch on the CPU: slow (hours per character) but private, nothing leaves the PC. The trainer is set up once in
/// the Art Maker folder (trainer/): uv (a small Python manager from GitHub) installs Python, PyTorch (CPU) and the
/// diffusers libraries into trainer/venv. Only software is downloaded; the art stays here.
/// </summary>
public static class LocalTrainer
{
	public const string UvUrl = "https://github.com/astral-sh/uv/releases/latest/download/uv-x86_64-pc-windows-msvc.zip";
	public const string TorchIndex = "https://download.pytorch.org/whl/cpu";
	public static readonly string[] Packages = { "diffusers==0.43.0", "peft==0.22.0", "transformers", "accelerate", "safetensors", "pillow", "numpy" };

	public static string Folder( ArtHome home ) => Path.Combine( home.Root, "trainer" );
	static string Uv( ArtHome home ) => Path.Combine( Folder( home ), OperatingSystem.IsWindows() ? "uv.exe" : "uv" );
	static string Python( ArtHome home ) => OperatingSystem.IsWindows()
		? Path.Combine( Folder( home ), "venv", "Scripts", "python.exe" )
		: Path.Combine( Folder( home ), "venv", "bin", "python" );
	static string ReadyMarker( ArtHome home ) => Path.Combine( Folder( home ), "ready.txt" );

	public static bool IsInstalled( ArtHome home ) => File.Exists( ReadyMarker( home ) ) && File.Exists( Python( home ) );

	/// <summary>Where a character's trained LoRA goes.</summary>
	public static string LoraPath( ArtHome home, CharacterSheet sheet ) => home.ModelPath( $"loras/characters/{sheet.Id}.safetensors" );

	/// <summary>Sets up the trainer (about 1.5 GB of downloads, once).</summary>
	public static async Task Install( ArtHome home, IProgress<string> progress, CancellationToken cancel )
	{
		var folder = Folder( home );
		Directory.CreateDirectory( folder );
		if ( !File.Exists( Uv( home ) ) )
		{
			progress?.Report( "Downloading uv (Python manager)..." );
			var zip = Path.Combine( folder, "uv.zip" );
			await Downloader.Download( new[] { UvUrl }, zip, "uv", null, cancel );
			using ( var archive = ZipFile.OpenRead( zip ) )
				foreach ( var entry in archive.Entries.Where( e => e.Name is "uv.exe" or "uvx.exe" ) )
					entry.ExtractToFile( Path.Combine( folder, entry.Name ), true );
			File.Delete( zip );
		}
		progress?.Report( "Installing Python..." );
		await RunTool( home, Uv( home ), $"venv \"{Path.Combine( folder, "venv" )}\" --python 3.12 --seed", progress, cancel );
		progress?.Report( "Installing PyTorch (CPU, about 250 MB)..." );
		await RunTool( home, Uv( home ), $"pip install --python \"{Python( home )}\" torch --index-url {TorchIndex}", progress, cancel );
		progress?.Report( "Installing diffusers and friends..." );
		await RunTool( home, Uv( home ), $"pip install --python \"{Python( home )}\" {string.Join( " ", Packages )}", progress, cancel );
		WriteScripts( home );
		File.WriteAllText( ReadyMarker( home ), DateTime.Now.ToString( "s" ) );
	}

	/// <summary>Writes the training scripts (shipped inside the app) into the trainer folder.</summary>
	public static void WriteScripts( ArtHome home )
	{
		var assembly = typeof( LocalTrainer ).Assembly;
		foreach ( var name in new[] { "train_lora.py", "run_local.py" } )
		{
			using var stream = assembly.GetManifestResourceStream( "CsArtMaker.Training." + name )
				?? throw new InvalidOperationException( "Missing training script " + name );
			using var file = File.Create( Path.Combine( Folder( home ), name ) );
			stream.CopyTo( file );
		}
	}

	static readonly Regex StepLine = new( @"step (\d+)/(\d+).*?([\d.]+) s/step", RegexOptions.Compiled );

	/// <summary>
	/// Trains one character: builds their training set from their reference pictures, trains on the CPU (reporting
	/// each step), then installs the LoRA on their sheet. Hours; cancel stops it cleanly.
	/// </summary>
	static void StopLeftover( string pidFile )
	{
		try
		{
			if ( !File.Exists( pidFile ) || !int.TryParse( File.ReadAllText( pidFile ).Trim(), out var pid ) )
				return;
			using var old = Process.GetProcessById( pid );
			if ( old.ProcessName.Contains( "python", StringComparison.OrdinalIgnoreCase ) )
			{
				old.Kill( true );
				old.WaitForExit( 10000 );
			}
		}
		catch ( Exception ) { }
	}

	static readonly Regex CheckpointLine = new( @"^CHECKPOINT (\d+) (.+)$", RegexOptions.Compiled );

	/// <summary>
	/// Trains one character. Four times along the way (25/50/75%, then the end) <paramref name="onCheckpoint"/> gets
	/// (LoRA file, step, steps, trigger, weight) so a test picture can be painted while training goes on. A stopped run
	/// keeps its progress (training/&lt;id&gt;/resume.pt) and continues from the last checkpoint next time.
	/// </summary>
	public static async Task<string> Train( ArtHome home, CharacterStore characters, CharacterSheet sheet, IProgress<EngineProgress> progress, CancellationToken cancel,
		Func<string, int, int, string, double, Task> onCheckpoint = null, int? steps = null )
	{
		if ( !IsInstalled( home ) )
			throw new InvalidOperationException( "Set up the trainer first (Characters > Training > Set up trainer)." );
		var checkpoint = ModelCatalog.PathOf( home, ModelCatalog.Checkpoint );
		if ( !File.Exists( checkpoint ) )
			throw new InvalidOperationException( "The main model (DreamShaper 8) isn't downloaded yet (Setup)." );
		WriteScripts( home );
		progress?.Report( new EngineProgress { Stage = $"Preparing {sheet.Name}'s training pictures", Overall = 0 } );
		var setFolder = Path.Combine( home.Root, "training", sheet.Id );
		var pidFile = Path.Combine( setFolder, "trainer.pid" );
		StopLeftover( pidFile );
		var resume = Path.Combine( setFolder, "resume.pt" );
		var configFile = Path.Combine( setFolder, "config.json" );
		TrainingConfig config = null;
		if ( File.Exists( resume ) && File.Exists( configFile ) )
		{
			// Continue a stopped run on the same pictures.
			try { config = JsonSerializer.Deserialize<TrainingConfig>( File.ReadAllText( configFile ) ); } catch ( Exception ) { }
			// New or changed reference pictures: start over with them rather than continue on the old set.
			if ( config is not null && config.Sources != TrainingSet.SourcesOf( sheet ) )
				config = null;
		}
		if ( config is null )
		{
			if ( File.Exists( resume ) )
				File.Delete( resume );
			config = await Task.Run( () => TrainingSet.Export( home, characters, sheet, setFolder ), cancel );
		}
		var output0 = LoraPath( home, sheet );
		if ( File.Exists( output0 ) && !File.Exists( resume ) && config.Sources == TrainingSet.SourcesOf( sheet ) && File.Exists( configFile )
			&& File.GetLastWriteTimeUtc( output0 ) >= File.GetLastWriteTimeUtc( configFile ) && (string.IsNullOrWhiteSpace( sheet.Lora ) || !File.Exists( sheet.Lora )) )
		{
			// Finished before the app could install it (stopped or switched off right at the end).
			TrainingSet.Install( home, characters, sheet, output0, config.Class == "dragon" ? 0.85 : 0.8 );
			return output0;
		}
		if ( steps is int wanted && wanted > 0 && wanted != config.Steps )
		{
			// A quick pilot (or a longer run): the saved progress is for another length, so it starts over.
			config.Steps = Math.Clamp( wanted, 100, 4000 );
			File.WriteAllText( configFile, JsonSerializer.Serialize( config, new JsonSerializerOptions { WriteIndented = true } ) );
		}
		var weight = config.Class == "dragon" ? 0.85 : 0.8;
		Task tests = Task.CompletedTask;
		void Test( string lora, int step, int steps )
		{
			if ( onCheckpoint is null )
				return;
			// Copy it: the trainer overwrites the checkpoint file at the next mark.
			var copy = Path.Combine( setFolder, $"test-{step}.safetensors" );
			try { File.Copy( lora, copy, true ); } catch ( Exception ) { return; }
			lock ( setFolder )
				tests = tests.ContinueWith( async _ =>
				{
					try { await onCheckpoint( copy, step, steps, config.Trigger, weight ); }
					catch ( Exception e ) { home.Log( $"training test {sheet.Name} step {step}: {e}" ); }
					finally { try { File.Delete( copy ); } catch ( Exception ) { } }
				} ).Unwrap();
		}
		var output = LoraPath( home, sheet );
		Directory.CreateDirectory( Path.GetDirectoryName( output )! );
		var log = Path.Combine( home.Root, "training", sheet.Id + "-training.log" );
		var started = DateTime.UtcNow;
		var info = new ProcessStartInfo( Python( home ),
			$"-u \"{Path.Combine( Folder( home ), "run_local.py" )}\" --set \"{setFolder}\" --base \"{checkpoint}\" --out \"{output}\" --resume \"{resume}\" --checkpoints 4" )
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
		};
		info.Environment["PYTHONUNBUFFERED"] = "1";
		// A trainer left running by an earlier session of the app (closed mid-run) is stopped first; its progress is saved.
		using var process = Process.Start( info ) ?? throw new IOException( "The trainer could not start." );
		try { File.WriteAllText( pidFile, process.Id.ToString() ); } catch ( Exception ) { }
		try { process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch ( Exception ) { }
		using var writer = new StreamWriter( log, false ) { AutoFlush = true };
		var tail = new Queue<string>();
		void Line( string text )
		{
			if ( text is null )
				return;
			lock ( writer )
			{
				writer.WriteLine( text );
				tail.Enqueue( text );
				if ( tail.Count > 12 )
					tail.Dequeue();
			}
			var c = CheckpointLine.Match( text );
			if ( c.Success )
			{
				Test( c.Groups[2].Value.Trim(), int.Parse( c.Groups[1].Value ), config.Steps );
				return;
			}
			var m = StepLine.Match( text );
			if ( m.Success )
			{
				var step = int.Parse( m.Groups[1].Value );
				var steps = int.Parse( m.Groups[2].Value );
				progress?.Report( new EngineProgress
				{
					Stage = $"Training {sheet.Name}",
					Step = step,
					Steps = steps,
					Image = 1,
					Images = 1,
					SecondsPerStep = double.Parse( m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture ),
					Overall = 0.03 + 0.97 * step / steps,
					Elapsed = (DateTime.UtcNow - started).TotalSeconds,
				} );
			}
			else if ( text.StartsWith( "Loading" ) || text.StartsWith( "Training" ) )
				progress?.Report( new EngineProgress { Stage = text.TrimEnd( '.' ), Overall = 0.02, Elapsed = (DateTime.UtcNow - started).TotalSeconds } );
		}
		process.OutputDataReceived += ( _, e ) => Line( e.Data );
		process.ErrorDataReceived += ( _, e ) => Line( e.Data );
		process.BeginOutputReadLine();
		process.BeginErrorReadLine();
		using ( cancel.Register( () => { try { process.Kill( true ); } catch ( Exception ) { } } ) )
			await process.WaitForExitAsync( CancellationToken.None );
		cancel.ThrowIfCancellationRequested();
		if ( process.ExitCode != 0 || !File.Exists( output ) )
			throw new IOException( $"Training {sheet.Name} failed. Last lines:\n{string.Join( "\n", tail )}\n(Full log: {log})" );
		TrainingSet.Install( home, characters, sheet, output, weight );
		Test( output, config.Steps, config.Steps );
		await tests;
		return output;
	}

	static async Task RunTool( ArtHome home, string exe, string args, IProgress<string> progress, CancellationToken cancel )
	{
		var info = new ProcessStartInfo( exe, args ) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
		info.Environment["UV_PYTHON_INSTALL_DIR"] = Path.Combine( Folder( home ), "python" );
		info.Environment["UV_CACHE_DIR"] = Path.Combine( Folder( home ), "cache" );
		using var process = Process.Start( info ) ?? throw new IOException( $"{Path.GetFileName( exe )} could not start." );
		var output = new System.Text.StringBuilder();
		process.OutputDataReceived += ( _, e ) => { if ( e.Data is not null ) { lock ( output ) output.AppendLine( e.Data ); progress?.Report( e.Data ); } };
		process.ErrorDataReceived += ( _, e ) => { if ( e.Data is not null ) { lock ( output ) output.AppendLine( e.Data ); progress?.Report( e.Data ); } };
		process.BeginOutputReadLine();
		process.BeginErrorReadLine();
		using ( cancel.Register( () => { try { process.Kill( true ); } catch ( Exception ) { } } ) )
			await process.WaitForExitAsync( CancellationToken.None );
		cancel.ThrowIfCancellationRequested();
		if ( process.ExitCode != 0 )
		{
			var text = output.ToString();
			home.Log( $"trainer setup: {exe} {args}\n{text}" );
			throw new IOException( "Trainer setup failed: " + string.Join( "\n", text.Split( '\n' ).TakeLast( 6 ) ) );
		}
	}
}
