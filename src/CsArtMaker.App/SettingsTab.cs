// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace CsArtMaker.App;

/// <summary>
/// Quality settings, explained: how big and how carefully the first picture is painted, and how it is finished
/// (enlarged, then repainted tile by tile for detail). Everything saves as you change it and is used by the app
/// and by Claude.
/// </summary>
public sealed class SettingsTab : ScrollViewer
{
	readonly MainWindow _main;
	ArtHome Home => _main.Studio.Home;

	readonly ComboBox _preset = new() { ItemsSource = QualitySettings.Presets, MinWidth = 200 };
	readonly TextBlock _estimate = new() { FontWeight = FontWeight.SemiBold, Margin = new Thickness( 0, 4, 0, 8 ), TextWrapping = TextWrapping.Wrap };
	readonly NumericUpDown _baseSize = Number( 512, 1024, 32 );
	readonly NumericUpDown _steps = Number( 8, 100, 1 );
	readonly NumericUpDown _cfg = Number( 1, 15, 0.5, "0.0" );
	readonly ComboBox _sampler = Choice( "dpm++2m", "dpm++2m_sde", "euler_a", "euler", "dpm++2s_a", "dpm2", "heun", "ipndm" );
	readonly ComboBox _scheduler = Choice( "karras", "discrete", "exponential", "ays", "sgm_uniform", "simple" );
	readonly CheckBox _finishNew = new() { Content = "Finish every new picture right away" };
	readonly NumericUpDown _scale = Number( 1, 3, 0.25, "0.00" );
	readonly ComboBox _upscaler = Choice( "esrgan", "smooth" );
	readonly NumericUpDown _passes = Number( 0, 3, 1 );
	readonly NumericUpDown _strength = Number( 0.1, 0.7, 0.05, "0.00" );
	readonly NumericUpDown _detailSteps = Number( 10, 100, 1 );
	readonly NumericUpDown _tileSize = Number( 512, 1024, 64 );
	readonly NumericUpDown _overlap = Number( 32, 320, 16 );
	readonly CheckBox _tileGuide = new() { Content = "Use the detail guide (ControlNet Tile) when it is downloaded" };
	readonly NumericUpDown _guideStrength = Number( 0.2, 1, 0.05, "0.00" );
	readonly ComboBox _attention = Choice( "auto", "flash", "off" );
	readonly CheckBox _tiledVae = new() { Content = "Decode big pictures in pieces (keeps memory low)" };
	bool _loading;

	public SettingsTab( MainWindow main )
	{
		_main = main;
		var page = new StackPanel { Spacing = 2, Margin = new Thickness( 12 ), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };

		page.Children.Add( Ui.Heading( "Quality" ) );
		page.Children.Add( Ui.Hint( "Pick a preset, or change any value below (that makes it Custom). Saved right away; Claude uses the same settings." ) );
		page.Children.Add( Ui.Labelled( "Preset", _preset, 220 ) );
		page.Children.Add( Ui.Hint( "Fast: no finishing (quick ideas). Standard: 1.5x with one light detail pass. High detail (default): 2x, sharp enlarger, one detail pass with the detail guide, about Nyxara's card-art size (1536 px). Maximum: 2.5x and two detail passes; slowest, most detail." ) );
		page.Children.Add( _estimate );

		page.Children.Add( Ui.Heading( "1. First picture" ) );
		page.Children.Add( Field( "Size (long side, px)", _baseSize, "The first painting. DreamShaper (SD 1.5) composes best at 640-832 px; bigger here tends to repeat heads or bodies. Detail comes from finishing, not from this." ) );
		page.Children.Add( Field( "Steps", _steps, "How many times the picture is refined. 28-40 is plenty; past 50 changes little." ) );
		page.Children.Add( Field( "Prompt strength (CFG)", _cfg, "How strictly it follows the description. 6-8 is natural; higher gets harsh, oversaturated colours." ) );
		page.Children.Add( Field( "Sampler", _sampler, "The painting method. dpm++2m is sharp and reliable; euler_a is softer and more varied." ) );
		page.Children.Add( Field( "Scheduler", _scheduler, "How the steps are spread. karras pairs well with dpm++2m." ) );

		page.Children.Add( Ui.Heading( "2. Finishing (resolution and detail)" ) );
		page.Children.Add( _finishNew );
		page.Children.Add( Ui.Hint( "Off: new pictures stay at the first size; press Finish on the ones you like (good for trying ideas fast)." ) );
		page.Children.Add( Field( "Final size (x first)", _scale, "2.0 turns 768 px into 1536 px. Up to 3.0." ) );
		page.Children.Add( Field( "Enlarger", _upscaler, "esrgan: Real-ESRGAN, a sharp AI enlarger (download on Setup). smooth: a plain resize, softer." ) );
		page.Children.Add( Field( "Detail passes", _passes, "Repaints the enlarged picture tile by tile, adding real detail: armour engraving, hair, runes, scales. 0 only enlarges." ) );
		page.Children.Add( Field( "Detail strength", _strength, "How much a detail pass may change. 0.25 stays very close; 0.35 adds clear detail; 0.5+ can redraw small parts (faces, hands)." ) );
		page.Children.Add( Field( "Detail steps", _detailSteps, "A pass runs about steps x strength of them (40 x 0.35 = 14)." ) );
		page.Children.Add( Field( "Tile size (px)", _tileSize, "Each piece painted at once. 768 fits an 8 GB card; lower if you see out-of-memory errors." ) );
		page.Children.Add( Field( "Tile overlap (px)", _overlap, "How much neighbouring tiles share, so seams blend away. 96-160." ) );
		page.Children.Add( _tileGuide );
		page.Children.Add( Field( "Detail guide strength", _guideStrength, "How firmly the guide holds the shapes. Higher keeps the picture as it is; lower lets the detail pass reinvent more." ) );

		page.Children.Add( Ui.Heading( "3. Engine" ) );
		page.Children.Add( Field( "Attention", _attention, "flash uses less graphics memory; try it if you get out-of-memory errors. auto lets the engine choose." ) );
		page.Children.Add( _tiledVae );
		page.Children.Add( new Separator { Margin = new Thickness( 0, 8 ) } );
		page.Children.Add( Ui.Row( Ui.Button( "Back to High detail", () => Apply( QualitySettings.Preset( QualitySettings.HighDetail ) ) ) ) );
		Content = page;

		_preset.SelectionChanged += ( _, _ ) =>
		{
			if ( !_loading && _preset.SelectedItem is string name && name != QualitySettings.Custom )
				Apply( QualitySettings.Preset( name ) );
		};
		foreach ( var n in new[] { _baseSize, _steps, _cfg, _scale, _passes, _strength, _detailSteps, _tileSize, _overlap, _guideStrength } )
			n.ValueChanged += ( _, _ ) => Changed();
		foreach ( var c in new[] { _sampler, _scheduler, _upscaler, _attention } )
			c.SelectionChanged += ( _, _ ) => Changed();
		foreach ( var c in new[] { _finishNew, _tileGuide, _tiledVae } )
			c.IsCheckedChanged += ( _, _ ) => Changed();

		Show( ArtSettings.Load( Home ).Quality ?? QualitySettings.Preset( QualitySettings.HighDetail ) );
	}

	static NumericUpDown Number( double min, double max, double step, string format = "0" ) => new()
	{
		Minimum = (decimal)min,
		Maximum = (decimal)max,
		Increment = (decimal)step,
		FormatString = format,
		MinWidth = 160,
		HorizontalAlignment = HorizontalAlignment.Left,
	};

	static ComboBox Choice( params string[] items ) => new() { ItemsSource = items, MinWidth = 160 };

	static Control Field( string label, Control control, string hint )
	{
		var grid = new Grid { ColumnDefinitions = new ColumnDefinitions( "220,190,*" ), Margin = new Thickness( 0, 3 ) };
		grid.Children.Add( new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center } );
		Grid.SetColumn( control, 1 );
		grid.Children.Add( control );
		var text = Ui.Hint( hint );
		text.VerticalAlignment = VerticalAlignment.Center;
		text.Margin = new Thickness( 10, 0, 0, 0 );
		Grid.SetColumn( text, 2 );
		grid.Children.Add( text );
		return grid;
	}

	void Show( QualitySettings q )
	{
		_loading = true;
		q = q.Clamped();
		_preset.SelectedItem = QualitySettings.Presets.Contains( q.Name ) ? q.Name : QualitySettings.Custom;
		_baseSize.Value = q.BaseSize;
		_steps.Value = q.Steps;
		_cfg.Value = (decimal)q.Cfg;
		_sampler.SelectedItem = q.Sampler;
		_scheduler.SelectedItem = q.Scheduler;
		_finishNew.IsChecked = q.FinishNew;
		_scale.Value = (decimal)q.Scale;
		_upscaler.SelectedItem = q.Upscaler;
		_passes.Value = q.DetailPasses;
		_strength.Value = (decimal)q.DetailStrength;
		_detailSteps.Value = q.DetailSteps;
		_tileSize.Value = q.TileSize;
		_overlap.Value = q.TileOverlap;
		_tileGuide.IsChecked = q.TileGuide;
		_guideStrength.Value = (decimal)q.TileGuideStrength;
		_attention.SelectedItem = q.Attention;
		_tiledVae.IsChecked = q.TiledVae;
		_loading = false;
		ShowEstimate( q );
	}

	QualitySettings Read() => new()
	{
		Name = QualitySettings.Custom,
		BaseSize = (int)(_baseSize.Value ?? 768),
		Steps = (int)(_steps.Value ?? 32),
		Cfg = (double)(_cfg.Value ?? 7),
		Sampler = _sampler.SelectedItem as string ?? "dpm++2m",
		Scheduler = _scheduler.SelectedItem as string ?? "karras",
		FinishNew = _finishNew.IsChecked == true,
		Scale = (double)(_scale.Value ?? 2),
		Upscaler = _upscaler.SelectedItem as string ?? "esrgan",
		DetailPasses = (int)(_passes.Value ?? 1),
		DetailStrength = (double)(_strength.Value ?? 0.35m),
		DetailSteps = (int)(_detailSteps.Value ?? 40),
		TileSize = (int)(_tileSize.Value ?? 768),
		TileOverlap = (int)(_overlap.Value ?? 128),
		TileGuide = _tileGuide.IsChecked == true,
		TileGuideStrength = (double)(_guideStrength.Value ?? 0.6m),
		Attention = _attention.SelectedItem as string ?? "auto",
		TiledVae = _tiledVae.IsChecked == true,
	};

	void Changed()
	{
		if ( _loading )
			return;
		var q = Read().Clamped();
		// Still a preset if every value matches it.
		foreach ( var name in QualitySettings.Presets.Where( p => p != QualitySettings.Custom ) )
		{
			var preset = QualitySettings.Preset( name ).Clamped();
			preset.Name = QualitySettings.Custom;
			if ( System.Text.Json.JsonSerializer.Serialize( preset ) == System.Text.Json.JsonSerializer.Serialize( q ) )
				q.Name = name;
		}
		Save( q );
		_loading = true;
		_preset.SelectedItem = q.Name;
		_loading = false;
	}

	void Apply( QualitySettings q )
	{
		Save( q );
		Show( q );
	}

	void Save( QualitySettings q )
	{
		var settings = ArtSettings.Load( Home );
		settings.Quality = q.Clamped();
		settings.Save( Home );
		ShowEstimate( settings.Quality );
	}

	void ShowEstimate( QualitySettings q )
	{
		var speed = ArtSettings.Load( Home ).LastSecondsPerImage;
		var (w, h) = q.SizeFor( "card" );
		var final = q.FinishNew ? $"finished at {(int)(w * q.Scale / 8) * 8} x {(int)(h * q.Scale / 8) * 8}" : "not finished automatically";
		var minutes = q.EstimateSeconds( speed ) / 60;
		_estimate.Text = $"Card pictures: first {w} x {h}, {final}. About {minutes:0.#} min per picture on this PC{(speed > 0 ? "" : " (estimate; make a test picture to measure)")}.";
	}
}
