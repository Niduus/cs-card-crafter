// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CsArtMaker.Engine;
using CsArtMaker.Game;
using CsArtMaker.Library;
using CsArtMaker.Prompting;
using CsArtMaker.Setup;

namespace CsArtMaker.App;

/// <summary>
/// Describe a picture and make it; then fix areas, vary, finish (bigger and sharper) and put it on a card.
/// Left: what to make. Middle: the chosen picture and what to do with it. Right: everything made so far.
/// </summary>
public sealed class CreateTab : Grid
{
	readonly MainWindow _main;
	Studio Studio => _main.Studio;

	// What to make
	readonly TextBox _description = Ui.Box( "Describe the picture, e.g. Luminous fighting Sin in a ruined cathedral, Sin wins", true, 110 );
	readonly ComboBox _mastery = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
	readonly WrapPanel _cast = new();
	readonly TextBlock _castHint = Ui.Hint( "" );
	readonly ComboBox _shape = new() { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = new[] { "card", "square", "portrait", "wide" }, SelectedIndex = 0 };
	readonly NumericUpDown _count = new() { Minimum = 1, Maximum = 4, Value = 2, Increment = 1, FormatString = "0" };
	readonly TextBox _seed = Ui.Box( "random" );
	readonly CheckBox _draft = new() { Content = "Fast draft (needs the LCM download)" };
	readonly TextBox _avoid = Ui.Box( "Things to keep out, e.g. helmet, blue" );
	readonly TextBlock _startFrom = Ui.Hint( "None" );
	readonly Slider _strength = new() { Minimum = 0.2, Maximum = 0.95, Value = 0.6 };
	readonly ComboBox _guide = new() { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = new[] { "None", "Pose", "Scribble", "Canny" }, SelectedIndex = 0 };
	readonly TextBlock _guideFile = Ui.Hint( "No guide picture" );
	readonly CheckBox _useRefs = new() { Content = "Use character reference pictures", IsChecked = true };
	string _startPath;
	string _guidePath;

	// Running
	readonly Button _make;
	readonly Button _cancel;
	readonly ProgressBar _progress = new() { Minimum = 0, Maximum = 1, Height = 6, Margin = new Thickness( 0, 6, 0, 2 ) };
	readonly TextBlock _status = Ui.Hint( "Ready." );
	CancellationTokenSource _running;

	// Chosen picture
	readonly PictureView _picture = new();
	readonly TextBlock _info = Ui.Hint( "Pick or make a picture." );
	readonly TextBox _fixText = Ui.Box( "What the marked area should show, e.g. a hand with five fingers gripping the sword" );
	readonly AutoCompleteBox _card = new() { Watermark = "Card name", MinWidth = 260, FilterMode = AutoCompleteFilterMode.ContainsOrdinal };
	readonly ToggleButton _look = new() { Content = "Look", IsChecked = true };
	readonly ToggleButton _mark = new() { Content = "Mark area to fix" };
	readonly ToggleButton _frame = new() { Content = "Card frame" };
	readonly CheckBox _favourite = new() { Content = "Favourite" };
	ArtRecord _chosen;

	// Gallery
	readonly StackPanel _gallery = new() { Spacing = 6 };

	public CreateTab( MainWindow main )
	{
		_main = main;
		ColumnDefinitions = new ColumnDefinitions( "360,*,240" );
		Margin = new Thickness( 8 );

		_mastery.ItemsSource = MasteryStyles.All.Select( m => m.Name ).ToList();
		_mastery.SelectedIndex = 0;
		_description.TextChanged += ( _, _ ) => ShowCastHint();

		_make = Ui.Button( "Make", () => _ = MakeNew() );
		_make.Classes.Add( "accent" );
		_cancel = Ui.Button( "Cancel", () => _running?.Cancel() );
		_cancel.IsEnabled = false;

		var left = new StackPanel { Spacing = 2, Margin = new Thickness( 0, 0, 10, 0 ) };
		left.Children.Add( Ui.Heading( "What to make" ) );
		left.Children.Add( _description );
		left.Children.Add( Ui.Labelled( "Mastery look", _mastery ) );
		left.Children.Add( Ui.Heading( "Characters" ) );
		left.Children.Add( Ui.Hint( "Leave all off to use the ones named in the description." ) );
		left.Children.Add( _cast );
		left.Children.Add( _castHint );
		left.Children.Add( _useRefs );
		left.Children.Add( Ui.Heading( "Shape and amount" ) );
		left.Children.Add( Ui.Labelled( "Shape", _shape ) );
		left.Children.Add( Ui.Labelled( "Pictures", _count ) );
		left.Children.Add( Ui.Labelled( "Seed", _seed ) );
		left.Children.Add( _draft );
		left.Children.Add( Ui.Labelled( "Keep out", _avoid ) );
		left.Children.Add( Ui.Heading( "Start from a picture (optional)" ) );
		left.Children.Add( Ui.Row( Ui.Button( "Choose...", () => _ = PickStart() ), Ui.Button( "Clear", () => SetStart( null ) ) ) );
		left.Children.Add( _startFrom );
		left.Children.Add( Ui.Labelled( "Change it", _strength ) );
		left.Children.Add( Ui.Heading( "Layout guide (optional)" ) );
		left.Children.Add( Ui.Labelled( "Guide", _guide ) );
		left.Children.Add( Ui.Row( Ui.Button( "Choose...", () => _ = PickGuide() ), Ui.Button( "Clear", () => SetGuide( null ) ) ) );
		left.Children.Add( _guideFile );
		left.Children.Add( Ui.Hint( "Pose = a stick figure, Scribble = a rough white-on-black sketch, Canny = any picture whose outlines to keep." ) );
		left.Children.Add( new Separator { Margin = new Thickness( 0, 8 ) } );
		left.Children.Add( Ui.Row( _make, _cancel ) );
		left.Children.Add( _progress );
		left.Children.Add( _status );
		var leftScroll = new ScrollViewer { Content = left };
		Children.Add( leftScroll );

		// Middle: picture + actions.
		foreach ( var (button, mode) in new[] { (_look, PictureMode.Look), (_mark, PictureMode.MarkArea), (_frame, PictureMode.CardFrame) } )
			button.Click += ( _, _ ) => SetMode( mode );
		_favourite.IsCheckedChanged += ( _, _ ) =>
		{
			if ( _chosen is null || _chosen.Favourite == (_favourite.IsChecked == true) )
				return;
			_chosen.Favourite = _favourite.IsChecked == true;
			Studio.Library.Save( _chosen );
		};

		var actions = new StackPanel { Spacing = 2, Margin = new Thickness( 0, 6, 0, 0 ) };
		actions.Children.Add( Ui.Row( _look, _mark, _frame, new Border { Width = 16 }, _favourite,
			Ui.Button( "Start from this", () => { if ( _chosen is not null ) SetStart( Studio.Library.PngPath( _chosen ) ); } ),
			Ui.Button( "Show file", () => { if ( _chosen is not null ) Ui.OpenInExplorer( Path.GetDirectoryName( Studio.Library.PngPath( _chosen ) ) ); } ) ) );
		var fixRow = new Grid { ColumnDefinitions = new ColumnDefinitions( "*,Auto" ) };
		fixRow.Children.Add( _fixText );
		var fixButton = Ui.Button( "Fix marked area", () => _ = FixArea(), "Repaints only the yellow boxes; the rest stays exactly as it is." );
		Grid.SetColumn( fixButton, 1 );
		fixRow.Children.Add( fixButton );
		actions.Children.Add( fixRow );
		actions.Children.Add( Ui.Row(
			Ui.Button( "Vary", () => _ = Rework( "vary" ), "Same idea, a little different." ),
			Ui.Button( "Finish (bigger, sharper)", () => _ = Rework( "finish" ), "Redraws it 1.75x bigger with more detail." ),
			new Border { Width = 16 },
			_card,
			Ui.Button( "Use as card art", UseAsCardArt, "Crops to the card frame and sets it as the card's art in the game folder. The old art is backed up." ) ) );
		actions.Children.Add( _info );

		var middle = new Grid { RowDefinitions = new RowDefinitions( "*,Auto" ) };
		middle.Children.Add( new Border { CornerRadius = new CornerRadius( 6 ), ClipToBounds = true, Child = _picture } );
		Grid.SetRow( actions, 1 );
		middle.Children.Add( actions );
		Grid.SetColumn( middle, 1 );
		Children.Add( middle );

		// Right: gallery.
		var right = new DockPanel { Margin = new Thickness( 10, 0, 0, 0 ) };
		var galleryTop = Ui.Row( Ui.Heading( "Made so far" ), Ui.Button( "Refresh", ReloadGallery ) );
		DockPanel.SetDock( galleryTop, Dock.Top );
		right.Children.Add( galleryTop );
		right.Children.Add( new ScrollViewer { Content = _gallery } );
		Grid.SetColumn( right, 2 );
		Children.Add( right );

		ReloadCharacters();
		ReloadCards();
		ReloadGallery();
	}

	// ---------------------------------------------------------------- lists

	public void ReloadCharacters()
	{
		_cast.Children.Clear();
		foreach ( var sheet in Studio.Characters.All() )
			_cast.Children.Add( new ToggleButton { Content = sheet.Name, Tag = sheet.Name, Margin = new Thickness( 0, 2, 4, 2 ), FontSize = 12 } );
		foreach ( ToggleButton t in _cast.Children )
			t.IsCheckedChanged += ( _, _ ) => ShowCastHint();
		ShowCastHint();
	}

	public void ReloadCards()
	{
		_ = Task.Run( () =>
		{
			try
			{
				var names = Studio.Game()?.All().Select( c => c.Name ).Distinct().OrderBy( n => n ).ToList() ?? new List<string>();
				Dispatcher.UIThread.Post( () => _card.ItemsSource = names );
			}
			catch ( Exception e )
			{
				Studio.Home.Log( "cards: " + e.Message );
			}
		} );
	}

	void ReloadGallery()
	{
		_gallery.Children.Clear();
		foreach ( var record in Studio.Library.List( 120 ) )
		{
			var path = Studio.Library.PngPath( record );
			var thumb = Ui.Thumb( path, 220 );
			if ( thumb is null )
				continue;
			var label = (record.Favourite ? "★ " : "") + record.Kind + " · " + record.Created.ToString( "MMM d HH:mm" );
			var tile = new Button
			{
				Padding = new Thickness( 2 ),
				HorizontalAlignment = HorizontalAlignment.Stretch,
				Content = new StackPanel { Children = { new Image { Source = thumb, Stretch = Stretch.Uniform, MaxHeight = 160 }, new TextBlock { Text = label, FontSize = 11, Opacity = 0.75 } } },
			};
			ToolTip.SetTip( tile, record.Description );
			var chosen = record;
			tile.Click += ( _, _ ) => Choose( chosen );
			_gallery.Children.Add( tile );
		}
	}

	void ShowCastHint()
	{
		var picked = Picked();
		if ( picked is not null )
		{
			_castHint.Text = "Using: " + string.Join( ", ", picked );
			return;
		}
		var found = PromptBuilder.Mentioned( _description.Text ?? "", Studio.Characters.All() ).Select( c => c.Name ).ToList();
		_castHint.Text = found.Count > 0 ? "Found in the description: " + string.Join( ", ", found ) : "No known characters named yet.";
	}

	/// <summary>The characters toggled on, or null to find them in the description.</summary>
	List<string> Picked()
	{
		var on = _cast.Children.OfType<ToggleButton>().Where( t => t.IsChecked == true ).Select( t => (string)t.Tag ).ToList();
		return on.Count > 0 ? on : null;
	}

	// ---------------------------------------------------------------- inputs

	async Task PickStart() => SetStart( await Ui.PickPicture( this, "Start from which picture?" ) ?? _startPath );

	void SetStart( string path )
	{
		_startPath = path;
		_startFrom.Text = path is null ? "None" : Path.GetFileName( path );
	}

	async Task PickGuide() => SetGuide( await Ui.PickPicture( this, "Guide picture" ) ?? _guidePath );

	void SetGuide( string path )
	{
		_guidePath = path;
		_guideFile.Text = path is null ? "No guide picture" : Path.GetFileName( path );
		if ( path is not null && _guide.SelectedIndex == 0 )
			_guide.SelectedIndex = 3;
	}

	void SetMode( PictureMode mode )
	{
		_picture.Mode = mode;
		_look.IsChecked = mode == PictureMode.Look;
		_mark.IsChecked = mode == PictureMode.MarkArea;
		_frame.IsChecked = mode == PictureMode.CardFrame;
	}

	void Choose( ArtRecord record )
	{
		_chosen = record;
		_picture.Bitmap = Ui.Load( Studio.Library.PngPath( record ) );
		_favourite.IsChecked = record.Favourite;
		var used = record.UsedOn.Count > 0 ? "\nOn cards: " + string.Join( ", ", record.UsedOn ) : "";
		_info.Text = $"{record.Width}x{record.Height} · seed {record.Seed} · {record.Kind}{(record.Draft ? " (draft)" : "")} · {record.Seconds:0} s\n{record.Description}{used}";
		if ( record.Characters.Count > 0 && Picked() is null && string.IsNullOrWhiteSpace( _description.Text ) )
			_description.Text = record.Description;
	}

	long? Seed() => long.TryParse( _seed.Text?.Trim(), out var s ) ? s : null;

	// ---------------------------------------------------------------- running

	async Task MakeNew()
	{
		if ( string.IsNullOrWhiteSpace( _description.Text ) )
		{
			_status.Text = "Describe the picture first.";
			return;
		}
		var guide = (GuideKind)_guide.SelectedIndex;
		if ( guide != GuideKind.None && _guidePath is null )
		{
			_status.Text = "Choose a guide picture, or set Guide to None.";
			return;
		}
		var request = new CreateRequest
		{
			Description = _description.Text.Trim(),
			Mastery = _mastery.SelectedItem as string ?? "",
			Characters = Picked(),
			Shape = _shape.SelectedItem as string ?? "card",
			Count = (int)(_count.Value ?? 2),
			Seed = Seed(),
			Draft = _draft.IsChecked == true,
			StartFrom = _startPath,
			Strength = _strength.Value,
			Guide = guide,
			GuideImage = guide == GuideKind.None ? null : _guidePath,
			UseReferences = _useRefs.IsChecked == true,
			Avoid = _avoid.Text ?? "",
		};
		await Run( "Making", ( progress, cancel ) => Studio.Create( request, progress, cancel ) );
	}

	async Task FixArea()
	{
		if ( _chosen is null || !_picture.HasAreas )
		{
			_status.Text = "Pick a picture, choose \"Mark area to fix\" and drag a box over what is wrong.";
			return;
		}
		var request = new FixRequest
		{
			Image = _chosen.Id,
			Area = _picture.AreaShapes,
			Description = string.IsNullOrWhiteSpace( _fixText.Text ) ? _chosen.Description : _fixText.Text.Trim(),
			Mastery = _chosen.Mastery,
			Characters = Picked(),
			Count = (int)(_count.Value ?? 2),
			Seed = Seed(),
			Draft = _draft.IsChecked == true,
			UseReferences = _useRefs.IsChecked == true,
			Avoid = _avoid.Text ?? "",
		};
		await Run( "Fixing", ( progress, cancel ) => Studio.Fix( request, progress, cancel ) );
	}

	async Task Rework( string kind )
	{
		if ( _chosen is null )
		{
			_status.Text = "Pick a picture first.";
			return;
		}
		var request = new ReworkRequest
		{
			Image = _chosen.Id,
			Kind = kind,
			Mastery = _chosen.Mastery,
			Characters = Picked(),
			Count = kind == "vary" ? (int)(_count.Value ?? 2) : 1,
			Seed = Seed(),
			Draft = _draft.IsChecked == true,
			UseReferences = _useRefs.IsChecked == true,
		};
		await Run( kind == "vary" ? "Varying" : "Finishing", ( progress, cancel ) => Studio.Rework( request, progress, cancel ) );
	}

	async Task Run( string what, Func<IProgress<EngineProgress>, CancellationToken, Task<StudioResult>> work )
	{
		if ( _running is not null )
			return;
		_running = new CancellationTokenSource();
		_make.IsEnabled = false;
		_cancel.IsEnabled = true;
		_progress.Value = 0;
		_status.Text = what + "...";
		var progress = new UiProgress<EngineProgress>( p =>
		{
			var images = p.Images > 1 ? $" (picture {Math.Max( 1, p.Image )} of {p.Images})" : "";
			if ( p.Steps > 0 )
			{
				_progress.Value = (Math.Max( 0, p.Image - 1 ) + (double)p.Step / p.Steps) / Math.Max( 1, p.Images );
				_status.Text = $"{what}: step {p.Step}/{p.Steps}{images}";
			}
			else if ( !string.IsNullOrWhiteSpace( p.Stage ) )
				_status.Text = $"{what}: {p.Stage}{images}";
		} );
		try
		{
			var result = await Task.Run( () => work( progress, _running.Token ) );
			var warnings = result.Warnings.Count > 0 ? "\n" + string.Join( "\n", result.Warnings ) : "";
			_status.Text = result.Records.Count > 0
				? $"Done: {result.Records.Count} picture(s) in {result.Took.TotalSeconds:0} s.{warnings}"
				: $"Nothing was made.{warnings}\n{EngineRunner.Tail( result.EngineLog, 6 )}";
			_progress.Value = 1;
			ReloadGallery();
			if ( result.Records.Count > 0 )
				Choose( result.Records[0] );
		}
		catch ( OperationCanceledException )
		{
			_status.Text = "Cancelled.";
		}
		catch ( Exception e )
		{
			_status.Text = e.Message;
			Studio.Home.Log( what + ": " + e );
			Crash.Report( what, e );
		}
		finally
		{
			_running.Dispose();
			_running = null;
			_make.IsEnabled = true;
			_cancel.IsEnabled = false;
		}
	}

	void UseAsCardArt()
	{
		if ( _chosen is null || string.IsNullOrWhiteSpace( _card.Text ) )
		{
			_status.Text = "Pick a picture and type the card's name.";
			return;
		}
		if ( _picture.Mode != PictureMode.CardFrame )
		{
			SetMode( PictureMode.CardFrame );
			_status.Text = "Place the card frame (drag to move, scroll to zoom), then press Use as card art again.";
			return;
		}
		try
		{
			var (relative, card) = Studio.UseAsCardArt( _chosen.Id, _card.Text.Trim(), _picture.FocusX, _picture.FocusY, _picture.Zoom );
			_status.Text = $"{card.Name} now uses {relative}. The old art is in the backups folder. Refresh the game to see it.";
			_chosen = Studio.Library.Get( _chosen.Id ) ?? _chosen;
		}
		catch ( Exception e )
		{
			_status.Text = e.Message;
		}
	}
}
