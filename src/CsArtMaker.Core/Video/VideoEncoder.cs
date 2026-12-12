// Copyright (c) 2026 Niduus. All rights reserved.
using System.Diagnostics;
using System.IO.Compression;
using CsArtMaker.Setup;
using SkiaSharp;

namespace CsArtMaker.Video;

/// <summary>
/// FFmpeg, used to turn rendered frames into MP4 (or WebM with transparency). The Windows build comes from
/// BtbN/FFmpeg-Builds on GitHub (free, no account); only ffmpeg.exe is kept.
/// </summary>
public static class FfmpegSetup
{
	public const string Url = "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip";
	public const long ApproxBytes = 206_000_000;

	public static string LocalPath( ArtHome home ) => Path.Combine( home.Root, "tools", OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg" );

	/// <summary>The FFmpeg to use: the downloaded one, else one on the PATH; null when there is none.</summary>
	public static string Find( ArtHome home )
	{
		var local = LocalPath( home );
		if ( File.Exists( local ) )
			return local;
		var name = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
		foreach ( var dir in (Environment.GetEnvironmentVariable( "PATH" ) ?? "").Split( Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries ) )
		{
			var candidate = Path.Combine( dir.Trim(), name );
			if ( File.Exists( candidate ) )
				return candidate;
		}
		return null;
	}

	public static bool IsInstalled( ArtHome home ) => Find( home ) is not null;

	public static async Task Install( ArtHome home, IProgress<DownloadProgress> progress, CancellationToken cancel )
	{
		var zip = Path.Combine( home.Root, "ffmpeg-download.zip" );
		await Downloader.Download( new[] { Url }, zip, "Video encoder (FFmpeg)", progress, cancel );
		var target = LocalPath( home );
		Directory.CreateDirectory( Path.GetDirectoryName( target )! );
		using ( var archive = ZipFile.OpenRead( zip ) )
		{
			var exe = archive.Entries.FirstOrDefault( e => e.FullName.EndsWith( "bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase ) )
				?? throw new IOException( "The FFmpeg download has no ffmpeg.exe in it." );
			exe.ExtractToFile( target, true );
		}
		File.Delete( zip );
	}
}

/// <summary>Pipes raw RGBA frames into FFmpeg.</summary>
public sealed class VideoEncoder : IDisposable
{
	readonly Process _process;
	readonly Stream _input;
	readonly int _width;
	readonly int _height;
	readonly byte[] _buffer;
	readonly bool _alpha;
	readonly StringWriter _log = new();

	public VideoEncoder( string ffmpeg, string output, int width, int height, int fps, bool alpha )
	{
		_width = width;
		_height = height;
		_alpha = alpha;
		_buffer = new byte[width * height * 4];
		Directory.CreateDirectory( Path.GetDirectoryName( Path.GetFullPath( output ) )! );
		var codec = alpha
			? "-c:v libvpx-vp9 -pix_fmt yuva420p -b:v 0 -crf 22 -auto-alt-ref 0 -row-mt 1"
			: "-c:v libx264 -preset slow -crf 16 -pix_fmt yuv420p -movflags +faststart";
		var info = new ProcessStartInfo( ffmpeg,
			$"-hide_banner -loglevel error -y -f rawvideo -pix_fmt rgba -s {width}x{height} -r {fps} -i - {codec} -threads {Math.Max( 1, Environment.ProcessorCount - 2 )} \"{output}\"" )
		{
			RedirectStandardInput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
		};
		_process = Process.Start( info ) ?? throw new IOException( "FFmpeg could not start." );
		try { _process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch ( Exception ) { }
		_process.ErrorDataReceived += ( _, e ) => { if ( e.Data is not null ) lock ( _log ) _log.WriteLine( e.Data ); };
		_process.BeginErrorReadLine();
		_input = _process.StandardInput.BaseStream;
	}

	public void Write( SKBitmap frame )
	{
		var info = new SKImageInfo( _width, _height, SKColorType.Rgba8888, _alpha ? SKAlphaType.Unpremul : SKAlphaType.Premul );
		var handle = System.Runtime.InteropServices.GCHandle.Alloc( _buffer, System.Runtime.InteropServices.GCHandleType.Pinned );
		try
		{
			using var pixmap = frame.PeekPixels();
			pixmap.ReadPixels( info, handle.AddrOfPinnedObject(), _width * 4, 0, 0 );
		}
		finally
		{
			handle.Free();
		}
		_input.Write( _buffer, 0, _buffer.Length );
	}

	/// <summary>Closes the stream and waits for FFmpeg to finish the file.</summary>
	public void Finish()
	{
		_input.Close();
		_process.WaitForExit();
		if ( _process.ExitCode != 0 )
			throw new IOException( "FFmpeg failed: " + _log.ToString().Trim() );
	}

	public void Dispose()
	{
		try
		{
			if ( !_process.HasExited )
				_process.Kill();
		}
		catch ( Exception ) { }
		_process.Dispose();
	}
}
