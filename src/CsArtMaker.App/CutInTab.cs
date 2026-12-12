// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CsArtMaker.Library;
using CsArtMaker.Prompting;
using CsArtMaker.Video;

namespace CsArtMaker.App;

/// <summary>
/// Cut-in videos like Master Duel's ace summons: a finished picture of a character flies in over its blurred
/// scenery with Mastery speed lines, a flash and shake, a light sweep, particles and the name. 2.5D, made on the
/// CPU in under a minute, so the character stays exactly as painted.
/// </summary>
public sealed class CutInTab : Grid
{
	readonly MainWindow _main;
	Studio Studio => _main.Studio;

	readonly TextBlock _pictureText = Ui.Hint( "No picture chosen." );
	readonly ComboBox _background = new() { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = new[] { "The picture they were cut from", "Mastery colours only", "Another picture..." }, SelectedIndex = 0 };
	readonly TextBlock _backgroundText = Ui.Hint( "" );
	readonly ComboBox _mastery = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
	readonly TextBox _title = Ui.Box( "Big name, e.g. Sin" );
	readonly TextBox _subtitle = Ui.Box( "Small line, e.g. Fusion Cast" );
	readonly ComboBox _from = new() { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = new[] { "From the left", "From the right" }, SelectedIndex = 0 };
	readonly Slider _seconds = new() { Minimum = 1.5, Maximum = 8, Value = 3.2 };
	readonly TextBlock _secondsText = Ui.Hint( "" );
	readonly Slider _intensity = new() { Minimum = 0, Maximum = 1, Value = 0.8 };
	readonly ComboBox _size = new() { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = new[] { "1920 x 1080", "1280 x 720" }, SelectedIndex = 0 };
	readonly CheckBox _transparent = new() { Content = "Transparent (WebM, to overlay in the game)" };
	readonly Button _make;
	readonly Button _cancel;
	readonly LiveTracker _tracker = new();
	readonly TextBlock _ffmpegText = Ui.Hint( "" );

	readonly Image _poster = new() { Stretch = Stretch.Uniform };
	readonly TextBlock _resultText = Ui.Hint( "Make a cut-in to see it here." );
	readonly StackPanel _gallery = new() { Spacing = 6 };

	string _picture;
	string _backgroundPicture;
	ArtRecord _result;
	CancellationTokenSource _running;

	public CutInTab( MainWindow main )
	{
		_main = main;
		ColumnDefinitions = new ColumnDefinitions( "360,*,240" );
		Margin = new Thickness( 8 );

		_mastery.ItemsSource = new[] { "(the picture's Mastery)" }.Concat( MasteryStyles.All.Skip( 1 ).Select( m => m.Name ) ).ToList();
		_mastery.SelectedIndex = 0;
		_seconds.ValueChanged += ( _, _ ) => _secondsText.Text = $"{_seconds.Value:0.0} seconds";
		_secondsText.Text = $"{_seconds.Value:0.0} seconds";
		_background.SelectionChanged += async ( _, _ ) =>
		{
			if ( _background.SelectedIndex == 2 )
			{
				_backgroundPicture = await Ui.PickPicture( this, "Scenery picture" ) ?? _backgroundPicture;
				if ( _backgroundPicture is null )
					_background.SelectedIndex = 0;
			}
			_backgroundText.Text = _background.SelectedIndex == 2 && _backgroundPicture is not null ? Path.GetFileName( _backgroundPicture ) : "";
		};

		_make = Ui.Button( "Make cut-in", () => _ = Make() );
		_make.Classes.Add( "accent" );
		_cancel = Ui.Button( "Cancel", () => _running?.Cancel() );
		_cancel.IsEnabled = false;

		var left = new StackPanel { Spacing = 2, Margin = new Thickness( 0, 0, 10, 0 ) };
		left.Children.Add( Ui.Heading( "Character" ) );
		left.Children.Add( Ui.Hint( "A finished picture of one character works best. It is cut out automatically if it still has its background." ) );
		left.Children.Add( Ui.Row( Ui.Button( "Choose...", () => _ = PickPicture() ) ) );
		left.Children.Add( _pictureText );
		left.Children.Add( Ui.Heading( "Look" ) );
		left.Children.Add( Ui.Labelled( "Behind them", _background ) );
		left.Children.Add( _backgroundText );
		left.Children.Add( Ui.Labelled( "Mastery", _mastery ) );
		left.Children.Add( Ui.Labelled( "Name", _title ) );
		left.Children.Add( Ui.Labelled( "Line under it", _subtitle ) );
		left.Children.Add( Ui.Labelled( "Flies in", _from ) );
		left.Children.Add( Ui.Labelled( "Length", _seconds ) );
		left.Children.Add( _secondsText );
		left.Children.Add( Ui.Labelled( "Impact", _intensity ) );
		left.Children.Add( Ui.Hint( "Impact: how hard the speed lines, flash and camera shake hit." ) );
		left.Children.Add( Ui.Labelled( "Size", _size ) );
		left.Children.Add( _transparent );
		left.Children.Add( new Separator { Margin = new Thickness( 0, 8 ) } );
		left.Children.Add( Ui.Row( _make, _cancel ) );
		left.Children.Add( _tracker );
		left.Children.Add( _ffmpegText );
		var leftScroll = new ScrollViewer { Content = left };
		Ui.Scrolls( leftScroll );
		Children.Add( leftScroll );

		var middle = new Grid { RowDefinitions = new RowDefinitions( "*,Auto" ) };
		middle.Children.Add( new Border { CornerRadius = new CornerRadius( 6 ), ClipToBounds = true, Background = new SolidColorBrush( Color.FromRgb( 12, 12, 18 ) ), Child = _poster } );
		var actions = new StackPanel { Spacing = 2, Margin = new Thickness( 0, 6, 0, 0 ) };
		actions.Children.Add( Ui.Row(
			Ui.Button( "Play video", () => { if ( _result is not null && File.Exists( _result.Video ) ) Ui.OpenInExplorer( _result.Video ); } ),
			Ui.Button( "Show file", () => { if ( _result is not null ) Ui.OpenInExplorer( Path.GetDirectoryName( _result.Video ) ); } ) ) );
		actions.Children.Add( _resultText );
		Grid.SetRow( actions, 1 );
		middle.Children.Add( actions );
		Grid.SetColumn( middle, 1 );
		Children.Add( middle );

		var right = new DockPanel { Margin = new Thickness( 10, 0, 0, 0 ) };
		var top = Ui.Row( Ui.Heading( "Cut-ins so far" ), Ui.Button( "Refresh", ReloadGallery ) );
		DockPanel.SetDock( top, Dock.Top );
		right.Children.Add( top );
		right.Children.Add( new ScrollViewer { Content = _gallery } );
		Grid.SetColumn( right, 2 );
		Children.Add( right );

		ShowEncoder();
		ReloadGallery();
	}

	/// <summary>Starts a cut-in from a picture chosen elsewhere (the Create tab).</summary>
	public void Use( ArtRecord record )
	{
		_picture = Studio.Library.PngPath( record );
		_pictureText.Text = $"{record.Id}: {record.Description}";
		if ( string.IsNullOrWhiteSpace( _title.Text ) && record.Characters.Count == 1 )
			_title.Text = record.Characters[0];
		ShowEncoder();
	}

	public void ShowEncoder()
	{
		_ffmpegText.Text = FfmpegSetup.IsInstalled( Studio.Home ) ? "" : "Needs the Video encoder (FFmpeg, free): get it on the Setup tab.";
	}

	async Task PickPicture()
	{
		var path = await Ui.PickPicture( this, "Picture of the character" );
		if ( path is null )
			return;
		_picture = path;
		_pictureText.Text = Path.GetFileName( path );
	}

	async Task Make()
	{
		if ( _picture is null )
		{
			_tracker.Text = "Choose a picture of the character first.";
			return;
		}
		if ( _running is not null )
			return;
		var request = new CutInRequest
		{
			Image = _picture,
			Background = _background.SelectedIndex switch { 1 => "none", 2 => _backgroundPicture, _ => null },
			Mastery = _mastery.SelectedIndex > 0 ? _mastery.SelectedItem as string : "",
			Title = _title.Text?.Trim() ?? "",
			Subtitle = _subtitle.Text?.Trim() ?? "",
			Seconds = _seconds.Value,
			Intensity = _intensity.Value,
			Height = _size.SelectedIndex == 1 ? 720 : 1080,
			From = _from.SelectedIndex == 1 ? "right" : "left",
			Transparent = _transparent.IsChecked == true,
		};
		_running = new CancellationTokenSource();
		_make.IsEnabled = false;
		_cancel.IsEnabled = true;
		var progress = _tracker.Start( "Making the cut-in" );
		try
		{
			var token = _running.Token;
			var result = await Task.Run( () => Studio.MakeCutIn( request, progress, token ) );
			var warnings = result.Warnings.Count > 0 ? "\n" + string.Join( "\n", result.Warnings ) : "";
			_tracker.Stop( "Done." + warnings );
			if ( result.Records.Count > 0 )
				Show( result.Records[0] );
			ReloadGallery();
		}
		catch ( OperationCanceledException )
		{
			_tracker.Stop( "Cancelled.", false );
		}
		catch ( Exception e )
		{
			_tracker.Stop( e.Message, false );
			Studio.Home.Log( "cut-in: " + e );
		}
		finally
		{
			_running.Dispose();
			_running = null;
			_make.IsEnabled = true;
			_cancel.IsEnabled = false;
		}
	}

	void Show( ArtRecord record )
	{
		_result = record;
		_poster.Source = Ui.Load( Studio.Library.PngPath( record ) );
		_resultText.Text = $"{record.Description} · {record.Note} · press Play video to watch it.";
	}

	void ReloadGallery()
	{
		_gallery.Children.Clear();
		foreach ( var record in Studio.Library.List( 200 ).Where( r => r.Kind == "cutin" ).Take( 40 ) )
		{
			var r = record;
			var tile = new Button
			{
				Padding = new Thickness( 2 ),
				HorizontalAlignment = HorizontalAlignment.Stretch,
				Content = new StackPanel { Children = { new Image { Source = Ui.Thumb( Studio.Library.PngPath( r ), 220 ), Stretch = Stretch.Uniform }, Ui.Hint( r.Description ) } },
			};
			tile.Click += ( _, _ ) => Show( r );
			_gallery.Children.Add( tile );
		}
		if ( _gallery.Children.Count == 0 )
			_gallery.Children.Add( Ui.Hint( "None yet." ) );
	}
}
