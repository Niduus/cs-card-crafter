// Copyright (c) 2026 Niduus. All rights reserved.
namespace CsArtMaker.Engine;

/// <summary>One line for the live tracker: stage, step, speed, and time left for the whole job.</summary>
public static class ProgressText
{
	/// <param name="secondsLeft">Overrides the time left (the tracker counts it down between reports).</param>
	public static string Describe( EngineProgress p, double? secondsLeft = null )
	{
		var parts = new List<string> { string.IsNullOrWhiteSpace( p.Stage ) ? "Starting" : p.Stage };
		if ( p.Images > 1 && p.Steps > 0 )
			parts[0] += $" ({(p.Stage?.Contains( "detail", StringComparison.OrdinalIgnoreCase ) == true ? "tile" : "picture")} {Math.Max( 1, p.Image )} of {p.Images})";
		if ( p.Steps > 0 )
			parts.Add( $"step {p.Step}/{p.Steps}" );
		if ( p.SecondsPerStep > 0 )
			parts.Add( $"{p.SecondsPerStep:0.0} s/step" );
		if ( p.Overall >= 0 )
			parts.Add( $"{p.Overall * 100:0}% done" );
		if ( p.Elapsed > 0 )
			parts.Add( $"{Clock( p.Elapsed )} so far" );
		var left = secondsLeft ?? p.SecondsLeft;
		if ( left >= 0 )
			parts.Add( $"about {Clock( left )} left" );
		return string.Join( " · ", parts );
	}

	public static string Clock( double seconds )
	{
		var t = TimeSpan.FromSeconds( Math.Max( 0, seconds ) );
		return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
	}

	/// <summary>The progress bar value: the whole job when known, else this run.</summary>
	public static double Bar( EngineProgress p ) => p.Overall >= 0 ? p.Overall : Math.Max( 0, p.RunFraction );
}
