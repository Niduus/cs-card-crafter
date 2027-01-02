// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CsArtMaker.Engine;

namespace CsArtMaker.App;

/// <summary>
/// Quality settings, explained: how big and how carefully the first picture is painted, and how it is finished
/// (enlarged, then repainted tile by tile for detail). Everything saves as you change it and is used by the app
/// and by Claude.
/// </summary>
public sealed class SettingsTab : ScrollViewer
{
	// A ScrollViewer subclass is themed by its own type, which has no theme, so it fell back to a plain content
	// presenter that clipped the page with nothing to scroll. Use ScrollViewer's theme (scroll bars, wheel).
	protected override Type StyleKeyOverride => typeof( ScrollViewer );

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
	readonly ComboBox _finalSize = new() { ItemsSource = QualitySettings.FinalSizes.Select( v => $"{v} px" ).ToList(), MinWidth = 160 };
	readonly CheckBox _cleanCorners = new() { Content = "Clean the bottom corners (removes invented signatures and watermarks)" };
	readonly CheckBox _faceFix = new() { Content = "Keep each character's face 1:1: put in their card-art face (or repaint from their portrait when the head is turned)" };
	readonly CheckBox _keepResponsive = new() { Content = "Keep the PC responsive while painting" };
	readonly NumericUpDown _reserve = Number( 0.5, 3, 0.25, "0.00" );
	readonly ComboBox _upscaler = Choice( "esrgan", "smooth" );
	readonly NumericUpDown _passes = Number( 0, 3, 1 );
	readonly NumericUpDown _pop = Number( 0, 1, 0.1, "0.0" );
	readonly NumericUpDown _strength = Number( 0.1, 0.7, 0.05, "0.00" );
	readonly NumericUpDown _detailSteps = Number( 10, 100, 1 );
	readonly NumericUpDown _tileSize = Number( 384, 1024, 64 );
	readonly NumericUpDown _overlap = Number( 32, 320, 16 );
	readonly CheckBox _tileGuide = new() { Content = "Use the detail guide (ControlNet Tile) when it is downloaded" };
	readonly NumericUpDown _guideStrength = Number( 0.2, 1, 0.05, "0.00" );
	readonly ComboBox _attention = Choice( "auto", "flash", "off" );
	static readonly string[] ArtModels = { "DreamShaper 8 (SD 1.5)", "DreamShaper XL Turbo (SDXL)", "Nano Banana (Google, online)" };
	static readonly string[] ArtModelIds = { "sd15", "xl", "nano" };
	readonly ComboBox _artModel = new() { ItemsSource = ArtModels, MinWidth = 260 };
	readonly ComboBox _nanoModel = new() { ItemsSource = NanoBanana.Models, MinWidth = 160 };
	readonly ComboBox _nanoSize = new() { ItemsSource = NanoBanana.Sizes, MinWidth = 160 };
	readonly TextBox _nanoKey = new() { PasswordChar = '\u2022', Watermark = "paste your Google API key", MinWidth = 160 };
	readonly TextBlock _nanoStatus = Ui.Hint( "" );
	readonly CheckBox _nanoCheck = new() { Content = "Check each online picture against the character's references and repaint it when it drifts" };
	readonly TextBox _nanoCheckModel = new() { MinWidth = 160 };
	readonly NumericUpDown _nanoPass = Number( 0, 100, 5 );
	readonly NumericUpDown _nanoRetries = Number( 0, 5, 1 );
	readonly NumericUpDown _nanoCap = Number( 0, 1000, 1, "0.00" );
	readonly NumericUpDown _nanoPrice = Number( 0, 2, 0.005, "0.000" );
	readonly TextBox _nanoRules = Ui.Box( "", true, 260 );
	readonly TextBlock _nanoSpend = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness( 0, 4 ) };

	string ArtModelId => _artModel.SelectedIndex >= 0 && _artModel.SelectedIndex < ArtModelIds.Length ? ArtModelIds[_artModel.SelectedIndex] : "sd15";
	readonly CheckBox _tiledVae = new() { Content = "Decode big pictures in pieces (keeps memory low)" };
	bool _loading;

	public SettingsTab( MainWindow main )
	{
		_main = main;
		var page = new StackPanel { Spacing = 2, Margin = new Thickness( 12 ), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };

		page.Children.Add( Ui.Heading( "App limits" ) );
		page.Children.Add( Ui.Hint( "These apply to every picture, from the app and from Claude. When a request runs into one, the Create tab says so under What to make before anything is painted. Untick one to turn it off (for example the text finder if it flags something that isn't text); it saves right away. No nude or sexual pictures always stays on." ) );
		page.Children.Add( Ui.LimitsList( main.Studio.Home ) );

		page.Children.Add( Ui.Heading( "Quality" ) );
		page.Children.Add( Ui.Hint( "Pick a preset, or change any value below (that makes it Custom). Saved right away; Claude uses the same settings." ) );
		page.Children.Add( Ui.Labelled( "Preset", _preset, 220 ) );
		page.Children.Add( Ui.Hint( "Fast: no finishing (quick ideas). Standard: 1024 px with one light detail pass. High detail (default): 1536 px (Nyxara's card-art size), sharp enlarger, one detail pass with the detail guide. Maximum: 2048 px and two detail passes; slowest, most detail." ) );
		page.Children.Add( _estimate );

		page.Children.Add( Ui.Heading( "1. First picture" ) );
		page.Children.Add( Field( "Art model", _artModel, "DreamShaper XL Turbo paints smoother, more polished faces and light at about 1024 px in 8 steps (download it on Setup, about 7 GB). With it, look-alike references, pose guides and character LoRAs are left out (they are SD 1.5 only); faces come from the card-art face stamp. Nano Banana paints online through Google with your own API key (below): it sees the characters' reference pictures and keeps them far closer to the card art, at 1K-4K, about 20-60 s and a few cents per picture (Nano Banana 3 at 2K: about 5 cents). Every picture is checked against the references and repainted when it drifts (Online painting, below)." ) );
		page.Children.Add( Field( "Google API key", _nanoKey, "Only for the Google (Nano Banana) art model. Make one at aistudio.google.com (API keys) on a project with billing; Google charges per picture. Saved in the Art Maker folder, encrypted to your Windows account." ) );
		page.Children.Add( Ui.Row( Ui.Button( "Save key", SaveNanoKey ), Ui.Button( "Check key", () => _ = CheckNanoKey() ), Ui.Button( "Forget key", () => { NanoBanana.SaveKey( Home, "" ); _nanoKey.Text = ""; ShowNanoStatus(); } ) ) );
		page.Children.Add( _nanoStatus );
		page.Children.Add( Field( "Google model", _nanoModel, "gemini-nano-banana-3 is Nano Banana 3 (default, name not yet confirmed by Google's own page: real transparent cut-outs, strong face likeness). gemini-3-pro-image is Nano Banana Pro; gemini-3.1-flash-image is cheaper and less exact. Check key lists what your key can use; pick one of those if the default isn't there." ) );
		page.Children.Add( Field( "Google picture size", _nanoSize, "1K, 2K or 4K long side. 2K matches card art; 4K costs more. Pictures from Google are not finished again on this PC." ) );
		page.Children.Add( Ui.Heading( "Online painting (Google)" ) );
		page.Children.Add( _nanoSpend );
		page.Children.Add( Field( "Monthly cap (US $)", _nanoCap, "Online painting stops before any call that would pass this month's total (pictures and checks). 0 = no cap. Google's own billing page in AI Studio is the real bill; this is the app's estimate." ) );
		page.Children.Add( Field( "Price per picture (US $)", _nanoPrice, "0 = the app's estimate (Nano Banana 3: about $0.034 at 1K, $0.05 at 2K, $0.113 at 4K; from price lists, not Google's page). Put in the price from Google's pricing page to make the totals exact." ) );
		page.Children.Add( _nanoCheck );
		page.Children.Add( Ui.Hint( "A cheap Google text model looks at the new picture next to the character's references (card-art face and card art first) and scores the likeness 0-100, listing what is off. Under the pass score the picture is painted again with those fixes spelled out, and the best try is kept. Each check costs well under a cent; each repaint costs a full picture. Drifted tries are kept in the library, marked." ) );
		page.Children.Add( Field( "Pass score", _nanoPass, "80 = only small details may be off. Higher is stricter and repaints more often." ) );
		page.Children.Add( Field( "Repaints per picture", _nanoRetries, "How many more times a drifting picture may be painted (each one is billed). 2 means at most 3 pictures paid for one result. 0 = check only, never repaint." ) );
		page.Children.Add( Field( "Check model", _nanoCheckModel, "The Google model that does the comparing. gemini-flash-latest follows Google's newest Flash model; Check key lists what your key can use." ) );
		page.Children.Add( new TextBlock { Text = "House rules sent with every online picture", Margin = new Thickness( 0, 8, 0, 2 ) } );
		page.Children.Add( Ui.Hint( "Sent as Google's system instruction (it ranks above the request) and repeated as a final checklist at the end of every prompt, with each character's locks, notes and reference pictures. Edit if you like; empty = the defaults." ) );
		page.Children.Add( _nanoRules );
		page.Children.Add( Ui.Row( Ui.Button( "Save rules", () => Changed() ), Ui.Button( "Back to the default rules", () => { _nanoRules.Text = CsArtMaker.Prompting.NanoRules.Default; Changed(); } ) ) );
		page.Children.Add( Ui.Hint( "With Nano Banana, your description, the character sheets' words and up to 14 of their reference pictures (card art, design-sheet crops, the card-art face) are sent to Google for each picture. Text clean-up and background removal still run here. The other art models never send anything." ) );
		page.Children.Add( Field( "Size (long side, px)", _baseSize, "The first painting. DreamShaper (SD 1.5) composes best at 640-832 px; bigger here tends to repeat heads or bodies. Detail comes from finishing, not from this." ) );
		page.Children.Add( Field( "Steps", _steps, "How many times the picture is refined. 28-40 is plenty; past 50 changes little." ) );
		page.Children.Add( Field( "Prompt strength (CFG)", _cfg, "How strictly it follows the description. 6-8 is natural; higher gets harsh, oversaturated colours." ) );
		page.Children.Add( Field( "Sampler", _sampler, "The painting method. dpm++2m is sharp and reliable; euler_a is softer and more varied." ) );
		page.Children.Add( Field( "Scheduler", _scheduler, "How the steps are spread. karras pairs well with dpm++2m." ) );

		page.Children.Add( Ui.Heading( "2. Finishing (resolution and detail)" ) );
		page.Children.Add( _finishNew );
		page.Children.Add( Ui.Hint( "Used when Claude makes pictures. On the Create tab, Preview never finishes and Make final always does." ) );
		page.Children.Add( Field( "Final size (long side)", _finalSize, "The finished picture's long side. 1536 matches Nyxara's card art; 2048+ is poster size and takes much longer. The Create tab can pick another size for one run." ) );
		page.Children.Add( Field( "Enlarger", _upscaler, "esrgan: Real-ESRGAN, a sharp AI enlarger (download on Setup). smooth: a plain resize, softer." ) );
		page.Children.Add( Field( "Detail passes", _passes, "Repaints the enlarged picture tile by tile, adding real detail: armour engraving, hair, runes, scales. 0 only enlarges." ) );
		page.Children.Add( Field( "Detail strength", _strength, "How much a detail pass may change. 0.25 stays very close; 0.35 adds clear detail; 0.5+ can redraw small parts (faces, hands)." ) );
		page.Children.Add( Field( "Detail steps", _detailSteps, "A pass runs about steps x strength of them (40 x 0.35 = 14)." ) );
		page.Children.Add( Field( "Tile size (px)", _tileSize, "Each piece painted at once. 640 suits an 8 GB card; 768 spills out of graphics memory on an RX 580 and runs 5x slower (and stalls the PC)." ) );
		page.Children.Add( Field( "Tile overlap (px)", _overlap, "How much neighbouring tiles share, so seams blend away. 96-160." ) );
		page.Children.Add( _tileGuide );
		page.Children.Add( Field( "Detail guide strength", _guideStrength, "How firmly the guide holds the shapes. Higher keeps the picture as it is; lower lets the detail pass reinvent more." ) );
		page.Children.Add( Field( "Pop (light, glow, texture)", _pop, "Makes pictures catch the eye: rim light, glowing veins, texture, embers and particles in the prompt, plus clarity, bloom and richer colour on finished pictures. Style only; never changes a character's design. 0 = off." ) );
		page.Children.Add( _cleanCorners );
		page.Children.Add( _faceFix );

		page.Children.Add( Ui.Heading( "3. Engine" ) );
		page.Children.Add( Field( "Attention", _attention, "flash uses less graphics memory; try it if you get out-of-memory errors. auto lets the engine choose." ) );
		page.Children.Add( _tiledVae );

		page.Children.Add( Ui.Heading( "4. This PC" ) );
		page.Children.Add( _keepResponsive );
		page.Children.Add( Ui.Hint( "Runs the engine at lower priority, leaves two CPU cores free and keeps some graphics memory for Windows, so the PC doesn't freeze while painting. Turn off only for a little more speed." ) );
		page.Children.Add( Field( "Graphics memory to leave free (GB)", _reserve, "1 GB is usually enough. Raise it if the PC still stutters; lower it if you get out-of-memory errors." ) );
		page.Children.Add( new Separator { Margin = new Thickness( 0, 8 ) } );
		page.Children.Add( Ui.Row( Ui.Button( "Back to High detail", () => Apply( QualitySettings.Preset( QualitySettings.HighDetail ) ) ) ) );
		Content = page;
		Ui.Scrolls( this );

		_preset.SelectionChanged += ( _, _ ) =>
		{
			if ( !_loading && _preset.SelectedItem is string name && name != QualitySettings.Custom )
			{
				// A preset sets quality, not which art model or face rule is used.
				var preset = QualitySettings.Preset( name );
				preset.ArtModel = ArtModelId;
				preset.NanoModel = _nanoModel.SelectedItem as string ?? NanoBanana.Models[0];
				preset.NanoSize = _nanoSize.SelectedItem as string ?? "2K";
				preset.FaceFix = _faceFix.IsChecked == true;
				KeepOnline( preset, Read() );
				Apply( preset );
			}
		};
		var pc = ArtSettings.Load( Home );
		_keepResponsive.IsChecked = pc.KeepResponsive;
		_reserve.Value = (decimal)pc.ReserveVramGb;
		_reserve.IsEnabled = pc.KeepResponsive;
		_keepResponsive.IsCheckedChanged += ( _, _ ) => SavePc();
		_reserve.ValueChanged += ( _, _ ) => SavePc();
		foreach ( var n in new[] { _baseSize, _steps, _cfg, _passes, _pop, _strength, _detailSteps, _tileSize, _overlap, _guideStrength, _nanoPass, _nanoRetries, _nanoCap, _nanoPrice } )
			n.ValueChanged += ( _, _ ) => Changed();
		foreach ( var c in new[] { _sampler, _scheduler, _upscaler, _attention, _finalSize, _artModel, _nanoModel, _nanoSize } )
			c.SelectionChanged += ( _, _ ) => Changed();
		_nanoCheckModel.LostFocus += ( _, _ ) => Changed();
		_nanoRules.LostFocus += ( _, _ ) => Changed();
		// The spend line is fresh each time the tab is opened (pictures may have been painted since).
		AttachedToVisualTree += ( _, _ ) => _nanoSpend.Text = NanoSpend.Summary( Home, ArtSettings.Load( Home ).Quality );
		foreach ( var c in new[] { _finishNew, _tileGuide, _tiledVae, _cleanCorners, _faceFix, _nanoCheck } )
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
		var size = q.FinalSize > 0 ? q.FinalSize : (int)Math.Round( q.BaseSize * q.Scale );
		var nearest = QualitySettings.FinalSizes.OrderBy( v => Math.Abs( v - size ) ).First();
		_finalSize.SelectedIndex = Array.IndexOf( QualitySettings.FinalSizes, nearest );
		_cleanCorners.IsChecked = q.CleanCorners;
		_faceFix.IsChecked = q.FaceFix;
		_pop.Value = (decimal)q.Pop;
		_upscaler.SelectedItem = q.Upscaler;
		_passes.Value = q.DetailPasses;
		_strength.Value = (decimal)q.DetailStrength;
		_detailSteps.Value = q.DetailSteps;
		_tileSize.Value = q.TileSize;
		_overlap.Value = q.TileOverlap;
		_tileGuide.IsChecked = q.TileGuide;
		_guideStrength.Value = (decimal)q.TileGuideStrength;
		_attention.SelectedItem = q.Attention;
		_artModel.SelectedIndex = Math.Max( 0, Array.IndexOf( ArtModelIds, q.ArtModel ) );
		_nanoModel.SelectedItem = NanoBanana.Models.Contains( q.NanoModel ) ? q.NanoModel : NanoBanana.Models[0];
		_nanoSize.SelectedItem = NanoBanana.Sizes.Contains( q.NanoSize ) ? q.NanoSize : "2K";
		ShowNanoStatus();
		_nanoCheck.IsChecked = q.NanoCheck;
		_nanoCheckModel.Text = q.NanoCheckModel;
		_nanoPass.Value = q.NanoPassScore;
		_nanoRetries.Value = q.NanoRetries;
		_nanoCap.Value = (decimal)q.NanoMonthlyCap;
		_nanoPrice.Value = (decimal)q.NanoPicturePrice;
		_nanoRules.Text = CsArtMaker.Prompting.NanoRules.Current( q );
		_nanoSpend.Text = NanoSpend.Summary( Home, q );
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
		FinalSize = _finalSize.SelectedIndex >= 0 ? QualitySettings.FinalSizes[_finalSize.SelectedIndex] : 1536,
		CleanCorners = _cleanCorners.IsChecked == true,
		FaceFix = _faceFix.IsChecked == true,
		Pop = (double)(_pop.Value ?? 0.5m),
		Upscaler = _upscaler.SelectedItem as string ?? "esrgan",
		DetailPasses = (int)(_passes.Value ?? 1),
		DetailStrength = (double)(_strength.Value ?? 0.35m),
		DetailSteps = (int)(_detailSteps.Value ?? 40),
		TileSize = (int)(_tileSize.Value ?? 640),
		TileOverlap = (int)(_overlap.Value ?? 96),
		TileGuide = _tileGuide.IsChecked == true,
		TileGuideStrength = (double)(_guideStrength.Value ?? 0.6m),
		Attention = _attention.SelectedItem as string ?? "auto",
		ArtModel = ArtModelId,
		NanoModel = _nanoModel.SelectedItem as string ?? NanoBanana.Models[0],
		NanoSize = _nanoSize.SelectedItem as string ?? "2K",
		NanoCheck = _nanoCheck.IsChecked == true,
		NanoCheckModel = string.IsNullOrWhiteSpace( _nanoCheckModel.Text ) ? "gemini-flash-latest" : _nanoCheckModel.Text.Trim(),
		NanoPassScore = (int)(_nanoPass.Value ?? 80),
		NanoRetries = (int)(_nanoRetries.Value ?? 2),
		NanoMonthlyCap = (double)(_nanoCap.Value ?? 5m),
		NanoPicturePrice = (double)(_nanoPrice.Value ?? 0m),
		// The defaults are stored as empty, so later improvements to them reach this PC.
		NanoRules = (_nanoRules.Text ?? "").Trim() == CsArtMaker.Prompting.NanoRules.Default.Trim() ? "" : (_nanoRules.Text ?? "").Trim(),
		TiledVae = _tiledVae.IsChecked == true,
	};

	/// <summary>A quality preset never changes the online painting settings.</summary>
	static void KeepOnline( QualitySettings preset, QualitySettings now )
	{
		preset.NanoCheck = now.NanoCheck;
		preset.NanoCheckModel = now.NanoCheckModel;
		preset.NanoPassScore = now.NanoPassScore;
		preset.NanoRetries = now.NanoRetries;
		preset.NanoMonthlyCap = now.NanoMonthlyCap;
		preset.NanoPicturePrice = now.NanoPicturePrice;
		preset.NanoRules = now.NanoRules;
	}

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
			preset.ArtModel = q.ArtModel;
			preset.NanoModel = q.NanoModel;
			preset.NanoSize = q.NanoSize;
			KeepOnline( preset, q );
			if ( System.Text.Json.JsonSerializer.Serialize( preset ) == System.Text.Json.JsonSerializer.Serialize( q ) )
				q.Name = name;
		}
		Save( q );
		_loading = true;
		_preset.SelectedItem = q.Name;
		_loading = false;
	}

	void SaveNanoKey()
	{
		NanoBanana.SaveKey( Home, _nanoKey.Text );
		_nanoKey.Text = "";
		ShowNanoStatus();
	}

	void ShowNanoStatus()
	{
		var has = NanoBanana.HasKey( Home );
		_nanoStatus.Text = has ? "A Google API key is saved." : "No Google API key saved.";
		if ( ArtModelId == "nano" && !has )
			_nanoStatus.Text += " Nano Banana is chosen, so pictures are painted on this PC until a key is saved.";
	}

	async Task CheckNanoKey()
	{
		if ( !string.IsNullOrWhiteSpace( _nanoKey.Text ) )
			SaveNanoKey();
		var key = NanoBanana.Key( Home );
		if ( string.IsNullOrWhiteSpace( key ) )
		{
			ShowNanoStatus();
			return;
		}
		_nanoStatus.Text = "Checking the key with Google...";
		try
		{
			var all = await Task.Run( () => NanoBanana.AllModels( key, CancellationToken.None ) );
			var models = all.Where( n => n.Contains( "image" ) || n.Contains( "banana" ) ).ToList();
			var chosen = _nanoModel.SelectedItem as string ?? NanoBanana.Models[0];
			var checker = string.IsNullOrWhiteSpace( _nanoCheckModel.Text ) ? "gemini-flash-latest" : _nanoCheckModel.Text.Trim();
			var flash = all.Where( n => n.Contains( "flash" ) && !n.Contains( "image" ) && !n.Contains( "tts" ) && !n.Contains( "audio" ) && !n.Contains( "live" ) ).Take( 6 ).ToList();
			_nanoStatus.Text = models.Count == 0 ? "The key works, but it lists no image models."
				: $"The key works. Image models: {string.Join( ", ", models )}." + (models.Contains( chosen ) ? "" : $" {chosen} is not among them: pick one of these.")
				+ (all.Contains( checker ) ? $" Check model {checker}: available." : $" Check model {checker} is not listed; try one of: {string.Join( ", ", flash )}.");
		}
		catch ( Exception e )
		{
			_nanoStatus.Text = "Key check failed: " + e.Message;
		}
	}

	void SavePc()
	{
		var settings = ArtSettings.Load( Home );
		settings.KeepResponsive = _keepResponsive.IsChecked == true;
		settings.ReserveVramGb = (double)(_reserve.Value ?? 1m);
		settings.Save( Home );
		_reserve.IsEnabled = settings.KeepResponsive;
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
