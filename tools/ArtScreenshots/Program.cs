// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CsArtMaker;
using CsArtMaker.App;
using CsArtMaker.Library;

var output = args.Length > 0 ? args[0] : "screenshots";
var homeFolder = args.Length > 1 ? args[1] : Path.Combine( Path.GetTempPath(), "art-shots-home" );
var gameFolder = args.Length > 2 ? args[2] : "";
Directory.CreateDirectory( output );

var home = new ArtHome( homeFolder );
if ( gameFolder.Length > 0 )
	new ArtSettings { GameFolder = gameFolder }.Save( home );

// A few pictures in the library, so the gallery and the picture view have something to show.
var studio = new Studio( home );
if ( studio.Library.List().Count == 0 && gameFolder.Length > 0 )
{
	foreach ( var art in Directory.GetFiles( Path.Combine( gameFolder, "Assets", "cards", "art" ), "*.png" ).Take( 6 ) )
		studio.Library.Add( new ArtRecord { Kind = "create", Description = "sample: " + Path.GetFileNameWithoutExtension( art ), Width = 704, Height = 488, Seed = 42 }, art );
}

AppBuilder.Configure<ArtApp>()
	.UseSkia()
	.UseHeadless( new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false } )
	.SetupWithoutStarting();

void Pump()
{
	for ( var i = 0; i < 5; i++ )
		Dispatcher.UIThread.RunJobs();
}

void Save( Window window, string name )
{
	Pump();
	Thread.Sleep( 300 );
	Pump();
	AvaloniaHeadlessPlatform.ForceRenderTimerTick();
	Pump();
	window.CaptureRenderedFrame()?.Save( Path.Combine( output, name + ".png" ) );
	Console.WriteLine( "saved " + name );
}

var main = new MainWindow( home ) { Width = 1400, Height = 900 };
main.Show();
var tabs = main.GetVisualDescendants().OfType<TabControl>().First();
tabs.SelectedIndex = 0;
Save( main, "art-create" );

// Pick the first gallery picture, then show both overlays.
var create = main.GetVisualDescendants().OfType<CreateTab>().First();
var tile = create.GetVisualDescendants().OfType<Button>().FirstOrDefault( b => b.Content is StackPanel );
tile?.RaiseEvent( new Avalonia.Interactivity.RoutedEventArgs( Button.ClickEvent ) );
var description = create.GetVisualDescendants().OfType<TextBox>().First();
description.Text = "Luminous fighting Sin in a ruined cathedral, Sin wins";
Save( main, "art-create-picked" );
var picture = create.GetVisualDescendants().OfType<PictureView>().First();
create.GetVisualDescendants().OfType<ToggleButton>().First( t => (t.Content as string) == "Card frame" ).RaiseEvent( new Avalonia.Interactivity.RoutedEventArgs( Button.ClickEvent ) );
Save( main, "art-create-frame" );
Console.WriteLine( $"frame focus {picture.FocusX:0.00},{picture.FocusY:0.00} zoom {picture.Zoom}" );

Thread.Sleep( 4000 ); Pump();
tabs.SelectedIndex = 1;
var list = main.GetVisualDescendants().OfType<ListBox>().First(); list.SelectedIndex = 1;
Save( main, "art-characters" );
tabs.SelectedIndex = 2;
Save( main, "art-setup" );
