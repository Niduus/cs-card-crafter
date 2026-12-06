// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using CsCardCrafter.App;
using CsCardCrafter.App.Views;
using CsCardCrafter.Core.Cards;
// args: output folder, then card files; each renders to <output>/<file name>.png
var output = args[0]; Directory.CreateDirectory( output );
AppBuilder.Configure<App>().UseSkia().UseHeadless( new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false } ).SetupWithoutStarting();
void Pump() { for ( var i = 0; i < 5; i++ ) Dispatcher.UIThread.RunJobs(); }
var game = GameFolder.Find( "/home/user/cs-card-crafter" );
CsCardCrafter.App.Services.Images.Game = game;
foreach ( var path in args.Skip( 1 ) )
{
	var card = CardFile.Load( path );
	var w = new Window { Content = new CardFaceView { Card = card, Width = 762, Height = 1062 }, Width = 762, Height = 1062 };
	w.Show(); Pump(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Pump();
	w.CaptureRenderedFrame()?.Save( Path.Combine( output, Path.GetFileNameWithoutExtension( path ) + ".png" ) );
	Console.WriteLine( "saved " + card.Name );
	w.Close();
}
