// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CsArtMaker.Prompting;

namespace CsArtMaker.App;

/// <summary>
/// Group art made one character at a time, so nobody blends into anyone: a background, then each character
/// painted alone (1:1 with their own sheet, references and LoRA), cut out, placed where you say, shadowed and
/// blended in at the outline only.
/// </summary>
public sealed class SceneTab : Grid
{
	readonly MainWindow _main;
	Studio Studio => _main.Studio;

	static readonly (string Name, double X)[] Places =
	{
		("Far left", 0.14), ("Left", 0.3), ("Left of centre", 0.42), ("Centre", 0.5), ("Right of centre", 0.58), ("Right", 0.7), ("Far right", 0.86),
	};
	static readonly (string Name, double Height, double Y, int Layer)[] Depths =
	{
		("Back", 0.55, 0.82, 0), ("Middle", 0.7, 0.9, 1), ("Front", 0.85, 0.98, 2),
	};

	sealed class Row
	{
		public ComboBox Character = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
		public TextBox Pose = Ui.Box( "Pose / action, e.g. standing, sword raised" );
		public ComboBox Place = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
		public ComboBox Depth = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
		public CheckBox Flip = new() { Content = "Face the other way" };
	}

	readonly TextBox _background = Ui.Box( "The scene behind them, e.g. a ruined cathedral at dusk", true, 60 );
	readonly ComboBox _mastery = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
	readonly ComboBox _shape = new() { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = new[] { "card", "wide", "square" }, SelectedIndex = 0 };
	readonly List<Row> _rows = new();
	readonly StackPanel _rowPanel = new() { Spacing = 4 };
	readonly CheckBox _draft = new() { Content = "Rough previews (much faster)", IsChecked = true };
	readonly CheckBox _finish = new() { Content = "Finish (enlarge + gentle detail) after composing" };
	readonly Slider _light = new() { Minimum = 0, Maximum = 1, Value = 0.3 };
	readonly Button _make;
	readonly Button _cancel;
	readonly LiveTracker _tracker = new();
	readonly Image _view = new() { Stretch = Stretch.Uniform };
	readonly TextBlock _resultText = Ui.Hint( "Add the characters, then Make scene." );
	CancellationTokenSource _running;

	public SceneTab( MainWindow main )
	{
		_main = main;
		ColumnDefinitions = new ColumnDefinitions( "440,*" );
		Margin = new Thickness( 8 );
		_mastery.ItemsSource = new[] { "(none)" }.Concat( MasteryStyles.All.Skip( 1 ).Select( m => m.Name ) ).ToList();
		_mastery.SelectedIndex = 0;
		_make = Ui.Button( "Make scene", () => _ = Make() );
		_make.Classes.Add( "accent" );
		_cancel = Ui.Button( "Cancel", () => _running?.Cancel() );
		_cancel.IsEnabled = false;

		var left = new StackPanel { Spacing = 2, Margin = new Thickness( 0, 0, 10, 0 ) };
		left.Children.Add( Ui.Heading( "Scene" ) );
		left.Children.Add( Ui.Hint( "Characters are painted one by one, each alone with their own sheet, references and LoRA, then placed here. Nobody blends into anybody, and only their outlines are blended into the scene." ) );
		left.Children.Add( _background );
		left.Children.Add( Ui.LimitsPanel() );
		left.Children.Add( Ui.Labelled( "Mastery look", _mastery ) );
		left.Children.Add( Ui.Labelled( "Shape", _shape ) );
		left.Children.Add( Ui.Heading( "Characters" ) );
		left.Children.Add( _rowPanel );
		left.Children.Add( Ui.Row( Ui.Button( "Add character", () => AddRow() ), Ui.Button( "Remove last", RemoveRow ) ) );
		left.Children.Add( Ui.Labelled( "Scene light on them", _light ) );
		left.Children.Add( Ui.Hint( "How much the scene's colour tints them: 0 keeps their exact colours." ) );
		left.Children.Add( _draft );
		left.Children.Add( _finish );
		left.Children.Add( new Separator { Margin = new Thickness( 0, 8 ) } );
		left.Children.Add( Ui.Row( _make, _cancel ) );
		left.Children.Add( _tracker );
		var leftScroll = new ScrollViewer { Content = left };
		Ui.Scrolls( leftScroll );
		Children.Add( leftScroll );

		var middle = new Grid { RowDefinitions = new RowDefinitions( "*,Auto" ) };
		middle.Children.Add( new Border { CornerRadius = new CornerRadius( 6 ), ClipToBounds = true, Background = new SolidColorBrush( Color.FromRgb( 12, 12, 18 ) ), Child = _view } );
		Grid.SetRow( _resultText, 1 );
		middle.Children.Add( _resultText );
		Grid.SetColumn( middle, 1 );
		Children.Add( middle );

		AddRow( 1 );
		AddRow( 5 );
	}

	void AddRow( int place = 3 )
	{
		if ( _rows.Count >= 6 )
			return;
		var row = new Row();
		row.Character.ItemsSource = Studio.Characters.All().Select( c => c.Name ).OrderBy( n => n ).ToList();
		row.Place.ItemsSource = Places.Select( p => p.Name ).ToList();
		row.Place.SelectedIndex = Math.Clamp( place, 0, Places.Length - 1 );
		row.Depth.ItemsSource = Depths.Select( d => d.Name ).ToList();
		row.Depth.SelectedIndex = 1;
		_rows.Add( row );
		var box = new StackPanel { Spacing = 2, Margin = new Thickness( 0, 0, 0, 6 ) };
		box.Children.Add( Ui.Labelled( $"Character {_rows.Count}", row.Character ) );
		box.Children.Add( row.Pose );
		box.Children.Add( Ui.Labelled( "Where", row.Place ) );
		box.Children.Add( Ui.Labelled( "Depth", row.Depth ) );
		box.Children.Add( row.Flip );
		_rowPanel.Children.Add( new Border { BorderBrush = Brushes.DimGray, BorderThickness = new Thickness( 1 ), CornerRadius = new CornerRadius( 4 ), Padding = new Thickness( 6 ), Child = box } );
	}

	void RemoveRow()
	{
		if ( _rows.Count == 0 )
			return;
		_rows.RemoveAt( _rows.Count - 1 );
		_rowPanel.Children.RemoveAt( _rowPanel.Children.Count - 1 );
	}

	async Task Make()
	{
		var figures = _rows.Where( r => r.Character.SelectedItem is string ).Select( r =>
		{
			var place = Places[Math.Max( 0, r.Place.SelectedIndex )];
			var depth = Depths[Math.Max( 0, r.Depth.SelectedIndex )];
			return new ComposeFigure
			{
				Character = (string)r.Character.SelectedItem!,
				Description = string.IsNullOrWhiteSpace( r.Pose.Text ) ? "standing" : r.Pose.Text.Trim(),
				X = place.X,
				Y = depth.Y,
				Height = depth.Height,
				Layer = depth.Layer,
				Flip = r.Flip.IsChecked == true,
			};
		} ).ToList();
		if ( figures.Count == 0 )
		{
			_tracker.Text = "Pick at least one character.";
			return;
		}
		if ( _running is not null )
			return;
		var request = new ComposeRequest
		{
			BackgroundDescription = _background.Text?.Trim() ?? "",
			Mastery = _mastery.SelectedIndex > 0 ? _mastery.SelectedItem as string : "",
			Shape = _shape.SelectedItem as string ?? "card",
			Figures = figures,
			LightMatch = _light.Value,
			Draft = _draft.IsChecked == true,
			Finish = _finish.IsChecked == true,
		};
		_running = new CancellationTokenSource();
		_make.IsEnabled = false;
		_cancel.IsEnabled = true;
		var progress = _tracker.Start( "Making the scene" );
		try
		{
			var token = _running.Token;
			var result = await Task.Run( () => Studio.Compose( request, progress, token ) );
			_tracker.Stop( "Done." + (result.Warnings.Count > 0 ? "\n" + string.Join( "\n", result.Warnings ) : "" ) );
			var last = result.Records.LastOrDefault();
			if ( last is not null )
			{
				_view.Source = Ui.Load( Studio.Library.PngPath( last ) );
				_resultText.Text = $"{last.Id}: {last.Description} · open it on the Create tab to fix or finish.";
			}
		}
		catch ( OperationCanceledException )
		{
			_tracker.Stop( "Cancelled.", false );
		}
		catch ( Exception e )
		{
			_tracker.Stop( e.Message, false );
			Studio.Home.Log( "scene: " + e );
		}
		finally
		{
			_running.Dispose();
			_running = null;
			_make.IsEnabled = true;
			_cancel.IsEnabled = false;
		}
	}
}
