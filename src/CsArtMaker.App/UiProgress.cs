// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia.Threading;

namespace CsArtMaker.App;

/// <summary>
/// Progress that always reports on the window's thread, wherever it is created or reported from. (A plain
/// Progress made on a background thread calls back on that thread, and touching a control there kills the app.)
/// </summary>
public sealed class UiProgress<T> : IProgress<T>
{
	readonly Action<T> _report;

	public UiProgress( Action<T> report ) => _report = report;

	public void Report( T value ) => Dispatcher.UIThread.Post( () =>
	{
		try
		{
			_report( value );
		}
		catch ( Exception e )
		{
			Crash.Log( "progress", e );
		}
	} );
}
