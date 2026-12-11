// Copyright (c) 2026 Niduus. All rights reserved.
using System.Collections.Concurrent;
using CsArtMaker.Engine;

namespace CsArtMaker.Mcp;

/// <summary>A generation started by the helper; it keeps running between tool calls.</summary>
public sealed class ArtJob
{
	public string Id { get; init; } = "";
	public string What { get; init; } = "";
	public DateTime Started { get; } = DateTime.Now;
	public Task<StudioResult> Task { get; set; }
	public CancellationTokenSource Cancel { get; } = new();
	public EngineProgress Progress { get; set; }

	public string State => Task is null ? "starting"
		: Task.IsCompletedSuccessfully ? "done"
		: Task.IsCanceled || Cancel.IsCancellationRequested && Task.IsCompleted ? "cancelled"
		: Task.IsFaulted ? "failed"
		: "running";
}

/// <summary>Jobs by id. Generations take minutes, so tools start a job and check on it.</summary>
public sealed class JobList
{
	readonly ConcurrentDictionary<string, ArtJob> _jobs = new();
	int _next;

	public ArtJob Start( string what, Func<IProgress<EngineProgress>, CancellationToken, Task<StudioResult>> work )
	{
		var job = new ArtJob { Id = $"job{Interlocked.Increment( ref _next )}", What = what };
		var progress = new Progress<EngineProgress>( p => job.Progress = p );
		job.Task = System.Threading.Tasks.Task.Run( () => work( progress, job.Cancel.Token ) );
		_jobs[job.Id] = job;
		return job;
	}

	public ArtJob Get( string id ) => id is not null && _jobs.TryGetValue( id, out var j ) ? j : null;

	public IEnumerable<ArtJob> All => _jobs.Values.OrderBy( j => j.Started );
}
