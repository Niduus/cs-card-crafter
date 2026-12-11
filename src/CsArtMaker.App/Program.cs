// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;

namespace CsArtMaker.App;

static class Program
{
	[STAThread]
	public static void Main( string[] args ) => BuildAvaloniaApp().StartWithClassicDesktopLifetime( args );

	public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<ArtApp>().UsePlatformDetect().WithInterFont().LogToTrace();
}
