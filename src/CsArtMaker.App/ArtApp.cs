// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace CsArtMaker.App;

/// <summary>The app, built in code (no XAML) so the window stays one readable file per tab.</summary>
public sealed class ArtApp : Application
{
	public override void Initialize()
	{
		Styles.Add( new FluentTheme() );
		RequestedThemeVariant = ThemeVariant.Dark;
	}

	public override void OnFrameworkInitializationCompleted()
	{
		Crash.WatchUiThread();
		if ( ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop )
			desktop.MainWindow = new MainWindow( ArtHome.Open() );
		base.OnFrameworkInitializationCompleted();
	}
}
