// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;

namespace CsArtMaker.App;

static class Program
{
	[STAThread]
	public static void Main( string[] args )
	{
		Crash.Watch( ArtHome.Open() );
		try
		{
			BuildAvaloniaApp().StartWithClassicDesktopLifetime( args );
		}
		catch ( Exception e )
		{
			Crash.Log( "startup", e );
			throw;
		}
	}

	public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<ArtApp>().UsePlatformDetect().WithInterFont().LogToTrace();
}
