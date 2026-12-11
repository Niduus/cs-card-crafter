// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace CsArtMaker.App;

/// <summary>
/// Catches anything that goes wrong anywhere in the app: writes it to crash.log in the Art Maker folder and shows
/// it in a window instead of the app just closing.
/// </summary>
public static class Crash
{
	static ArtHome _home;
	static bool _showing;

	public static string LogFile => Path.Combine( (_home ?? ArtHome.Open()).Root, "crash.log" );

	public static void Watch( ArtHome home )
	{
		_home = home;
		AppDomain.CurrentDomain.UnhandledException += ( _, e ) => Log( "unhandled", e.ExceptionObject as Exception ?? new Exception( e.ExceptionObject?.ToString() ) );
		TaskScheduler.UnobservedTaskException += ( _, e ) =>
		{
			e.SetObserved();
			Report( "background task", e.Exception );
		};
	}

	/// <summary>Hooked to the window thread: the app keeps running after showing the error.</summary>
	public static void WatchUiThread() => Dispatcher.UIThread.UnhandledException += ( _, e ) =>
	{
		e.Handled = true;
		Report( "window", e.Exception );
	};

	public static void Log( string where, Exception e )
	{
		try
		{
			var root = (_home ?? ArtHome.Open()).Root;
			Directory.CreateDirectory( root );
			File.AppendAllText( Path.Combine( root, "crash.log" ), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {where}: {e}{Environment.NewLine}{Environment.NewLine}" );
		}
		catch ( Exception )
		{
			// Nowhere to write; nothing more to do.
		}
	}

	/// <summary>Logs the error and shows it in a small window.</summary>
	public static void Report( string where, Exception e )
	{
		Log( where, e );
		Dispatcher.UIThread.Post( () =>
		{
			if ( _showing )
				return;
			try
			{
				_showing = true;
				var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
				var text = new TextBox { Text = $"{e.GetType().Name}: {e.Message}\n\nSaved to {LogFile}\n\n{e}", IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true };
				var close = new Button { Content = "OK", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness( 0, 8, 0, 0 ) };
				var panel = new DockPanel { Margin = new Thickness( 12 ) };
				var title = new TextBlock { Text = "Something went wrong. Send this to Claude:", FontWeight = FontWeight.SemiBold, Margin = new Thickness( 0, 0, 0, 8 ) };
				DockPanel.SetDock( title, Dock.Top );
				DockPanel.SetDock( close, Dock.Bottom );
				panel.Children.Add( title );
				panel.Children.Add( close );
				panel.Children.Add( new ScrollViewer { Content = text } );
				var window = new Window { Title = "CS Art Maker error", Width = 720, Height = 440, Content = panel, WindowStartupLocation = WindowStartupLocation.CenterOwner };
				close.Click += ( _, _ ) => window.Close();
				window.Closed += ( _, _ ) => _showing = false;
				if ( owner is not null && owner.IsVisible )
					window.Show( owner );
				else
					window.Show();
			}
			catch ( Exception )
			{
				_showing = false;
			}
		} );
	}
}
