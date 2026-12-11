// Copyright (c) 2026 Niduus. All rights reserved.
using System.Net.Http.Headers;

namespace CsArtMaker.Setup;

/// <summary>Progress of one download: bytes so far and the total when known.</summary>
public readonly record struct DownloadProgress( string Name, long Done, long Total )
{
	public double Fraction => Total > 0 ? Math.Clamp( (double)Done / Total, 0, 1 ) : 0;
	public override string ToString() => Total > 0
		? $"{Name}: {Done / 1_000_000.0:0} of {Total / 1_000_000.0:0} MB"
		: $"{Name}: {Done / 1_000_000.0:0} MB";
}

/// <summary>
/// Downloads big files into a ".part" file and renames it when finished, so a stopped download resumes where it
/// left off next time and a half file never counts as installed.
/// </summary>
public static class Downloader
{
	static readonly HttpClient Http = MakeClient();

	static HttpClient MakeClient()
	{
		var http = new HttpClient( new HttpClientHandler { AllowAutoRedirect = true } ) { Timeout = Timeout.InfiniteTimeSpan };
		http.DefaultRequestHeaders.UserAgent.ParseAdd( "CSArtMaker/1.0" );
		return http;
	}

	public static HttpClient Client => Http;

	/// <summary>Tries each address in turn until one works.</summary>
	public static async Task Download( IReadOnlyList<string> urls, string target, string name, IProgress<DownloadProgress> progress, CancellationToken cancel )
	{
		Exception last = null;
		foreach ( var url in urls )
		{
			try
			{
				await DownloadOne( url, target, name, progress, cancel );
				return;
			}
			catch ( OperationCanceledException )
			{
				throw;
			}
			catch ( Exception e )
			{
				last = e;
			}
		}
		throw new IOException( $"Could not download {name}: {last?.Message}", last );
	}

	static async Task DownloadOne( string url, string target, string name, IProgress<DownloadProgress> progress, CancellationToken cancel )
	{
		Directory.CreateDirectory( Path.GetDirectoryName( target )! );
		var part = target + ".part";
		var have = File.Exists( part ) ? new FileInfo( part ).Length : 0;

		using var request = new HttpRequestMessage( HttpMethod.Get, url );
		if ( have > 0 )
			request.Headers.Range = new RangeHeaderValue( have, null );
		using var response = await Http.SendAsync( request, HttpCompletionOption.ResponseHeadersRead, cancel );
		if ( response.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable )
		{
			// The part file is already complete.
			File.Move( part, target, true );
			return;
		}
		response.EnsureSuccessStatusCode();

		var resumed = have > 0 && response.StatusCode == System.Net.HttpStatusCode.PartialContent;
		if ( !resumed )
			have = 0;
		var total = response.Content.Headers.ContentLength is long length ? length + have : -1;

		await using ( var source = await response.Content.ReadAsStreamAsync( cancel ) )
		await using ( var file = new FileStream( part, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20 ) )
		{
			var buffer = new byte[1 << 20];
			var done = have;
			var lastReport = DateTime.MinValue;
			int read;
			while ( (read = await source.ReadAsync( buffer, cancel )) > 0 )
			{
				await file.WriteAsync( buffer.AsMemory( 0, read ), cancel );
				done += read;
				if ( (DateTime.UtcNow - lastReport).TotalMilliseconds > 250 )
				{
					lastReport = DateTime.UtcNow;
					progress?.Report( new DownloadProgress( name, done, total ) );
				}
			}
			progress?.Report( new DownloadProgress( name, done, total ) );
			if ( total > 0 && done < total )
				throw new IOException( "The download stopped early." );
		}
		File.Move( part, target, true );
	}
}
