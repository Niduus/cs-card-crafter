// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using CsArtMaker.Engine;

namespace CsArtMaker.App;

/// <summary>
/// The live tracker: a bar for the whole job and a line with the stage, step, speed, time so far and time left.
/// It ticks every second on its own, so the clock keeps moving between the engine's step reports.
/// </summary>
public sealed class LiveTracker : StackPanel
{
	readonly ProgressBar _bar = new() { Minimum = 0, Maximum = 1, Height = 8, Margin = new Thickness( 0, 6, 0, 2 ) };
	readonly TextBlock _line = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.85 };
	readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds( 1 ) };
	DateTime _started;
	EngineProgress? _last;
	DateTime _lastAt;
	string _what = "";

	public LiveTracker()
	{
		Children.Add( _bar );
		Children.Add( _line );
		_timer.Tick += ( _, _ ) => Show();
		_line.Text = "Ready.";
	}

	public UiProgress<EngineProgress> Start( string what )
	{
		_what = what;
		_started = DateTime.UtcNow;
		_last = null;
		_bar.Value = 0;
		_bar.IsIndeterminate = true;
		_line.Text = what + "...";
		_timer.Start();
		return new UiProgress<EngineProgress>( p =>
		{
			_last = p;
			_lastAt = DateTime.UtcNow;
			Show();
		} );
	}

	/// <summary>Stops the clock and shows a final message.</summary>
	public void Stop( string text, bool done = true )
	{
		_timer.Stop();
		_bar.IsIndeterminate = false;
		if ( done )
			_bar.Value = 1;
		_line.Text = text + $" ({ProgressText.Clock( (DateTime.UtcNow - _started).TotalSeconds )})";
	}

	public string Text
	{
		set => _line.Text = value;
	}

	void Show()
	{
		var elapsed = (DateTime.UtcNow - _started).TotalSeconds;
		if ( _last is not EngineProgress p )
		{
			_line.Text = $"{_what}... {ProgressText.Clock( elapsed )}";
			return;
		}
		// Between reports, move the clock on and count the time left down from the last report.
		var since = (DateTime.UtcNow - _lastAt).TotalSeconds;
		var left = p.SecondsLeft >= 0 ? Math.Max( 0, p.SecondsLeft - since ) : -1;
		_line.Text = ProgressText.Describe( p with { Elapsed = Math.Max( p.Elapsed, elapsed ) }, left );
		var bar = ProgressText.Bar( p );
		_bar.IsIndeterminate = bar <= 0;
		_bar.Value = bar;
	}
}
