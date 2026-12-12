// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CsArtMaker.Engine;
using CsArtMaker.Game;
using CsArtMaker.Setup;
using CsArtMaker.Video;

namespace CsArtMaker.App;

/// <summary>Folders, the engine, the free model downloads, a speed test, and connecting Claude.</summary>
public sealed class SetupTab : ScrollViewer
{
	// A ScrollViewer subclass is themed by its own type, which has no theme, so it fell back to a plain content
	// presenter that clipped the page with nothing to scroll. Use ScrollViewer's theme (scroll bars, wheel).
	protected override Type StyleKeyOverride => typeof( ScrollViewer );

	readonly MainWindow _main;
	Studio Studio => _main.Studio;
	ArtHome Home => _main.Studio.Home;

	readonly TextBlock _homeText = Ui.Hint( "" );
	readonly TextBlock _gameText = Ui.Hint( "" );
	readonly TextBlock _engineText = Ui.Hint( "" );
	readonly ComboBox _backend = new() { ItemsSource = new[] { "auto", "vulkan0", "vulkan1", "cpu" }, MinWidth = 140 };
	readonly StackPanel _models = new() { Spacing = 4 };
	readonly ProgressBar _progress = new() { Minimum = 0, Maximum = 1, Height = 6, Margin = new Thickness( 0, 6, 0, 2 ) };
	readonly TextBlock _status = Ui.Hint( "" );
	readonly TextBlock _claudeText = Ui.Hint( "" );
	readonly TextBlock _ffmpegText = Ui.Hint( "" );
	readonly List<Button> _busyButtons = new();
	CancellationTokenSource _running;

	public SetupTab( MainWindow main )
	{
		_main = main;
		var page = new StackPanel { Spacing = 2, Margin = new Thickness( 12 ), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };

		page.Children.Add( Ui.Heading( "1. Folders" ) );
		page.Children.Add( Ui.Row( new TextBlock { Text = "Art Maker folder", Width = 130, VerticalAlignment = VerticalAlignment.Center }, Ui.Button( "Change...", () => _ = ChangeHome() ), Ui.Button( "Open", () => Ui.OpenInExplorer( Home.Root ) ) ) );
		page.Children.Add( _homeText );
		page.Children.Add( Ui.Row( new TextBlock { Text = "Chaos Spells game", Width = 130, VerticalAlignment = VerticalAlignment.Center }, Ui.Button( "Choose...", () => _ = ChangeGame() ) ) );
		page.Children.Add( _gameText );

		page.Children.Add( Ui.Heading( "2. Engine (stable-diffusion.cpp, Vulkan)" ) );
		page.Children.Add( Ui.Hint( "Runs on AMD cards like the RX 580 through Vulkan. A small download from GitHub. No Python needed." ) );
		page.Children.Add( Ui.Row( Busy( Ui.Button( "Install or update engine", () => _ = Work( "Engine", InstallEngine ) ) ) ) );
		page.Children.Add( _engineText );
		_backend.SelectionChanged += ( _, _ ) =>
		{
			var settings = ArtSettings.Load( Home );
			if ( _backend.SelectedItem is string b && settings.Backend != b )
			{
				settings.Backend = b;
				settings.Save( Home );
			}
		};
		page.Children.Add( Ui.Labelled( "Graphics device", _backend, 130 ) );
		page.Children.Add( Ui.Hint( "Leave on auto. If it picks the wrong card (or the built-in graphics), try vulkan1." ) );

		page.Children.Add( Ui.Heading( "3. Models (free downloads)" ) );
		page.Children.Add( Ui.Row(
			Busy( Ui.Button( "Download what's needed", () => _ = Work( "Downloads", c => DownloadModels( true, c ) ) ) ),
			Busy( Ui.Button( "Download everything", () => _ = Work( "Downloads", c => DownloadModels( false, c ) ) ) ) ) );
		page.Children.Add( _models );
		page.Children.Add( Ui.Heading( "Video encoder (for cut-ins)" ) );
		page.Children.Add( Ui.Hint( "FFmpeg turns cut-in frames into MP4 or WebM videos. Free, about 200 MB from GitHub; only ffmpeg.exe is kept." ) );
		page.Children.Add( Ui.Row( Busy( Ui.Button( "Get the video encoder", () => _ = Work( "Video encoder", InstallFfmpeg ) ) ) ) );
		page.Children.Add( _ffmpegText );

		page.Children.Add( Ui.Heading( "4. Test" ) );
		page.Children.Add( Ui.Row( Busy( Ui.Button( "Make a test picture", () => _ = Work( "Test", TestSpeed ) ) ), Ui.Button( "Cancel", () => _running?.Cancel() ), Ui.Button( "Open log", () => Ui.OpenInExplorer( Home.LogFile ) ) ) );
		page.Children.Add( _progress );
		page.Children.Add( _status );

		page.Children.Add( Ui.Heading( "5. Connect Claude" ) );
		page.Children.Add( Ui.Hint( "Lets Claude make and fix art on this PC (through the Claude desktop app), read the character sheets and keep your corrections. Restart the Claude desktop app afterwards." ) );
		page.Children.Add( Ui.Row( Ui.Button( "Connect to Claude", ConnectClaude ) ) );
		page.Children.Add( _claudeText );

		Content = page;
		Ui.Scrolls( this );
		Refresh();
	}

	Button Busy( Button b )
	{
		_busyButtons.Add( b );
		return b;
	}

	static string HelperExe => Path.Combine( AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "CSArtMakerMcp.exe" : "CSArtMakerMcp" );

	void Refresh()
	{
		var settings = ArtSettings.Load( Home );
		_homeText.Text = Home.Root;
		var game = Studio.Game();
		_gameText.Text = game is null ? "Not found. Choose the chaos_spells folder (the one with Assets in it)." : game.Folder;
		_engineText.Text = EngineSetup.IsInstalled( Home )
			? $"Installed: {EngineSetup.InstalledTag( Home )}" + (settings.LastSecondsPerImage > 0 ? $" · last picture took {settings.LastSecondsPerImage:0} s" : "")
			: "Not installed yet.";
		_backend.SelectedItem = string.IsNullOrWhiteSpace( settings.Backend ) ? "auto" : settings.Backend;

		_models.Children.Clear();
		foreach ( var item in ModelCatalog.All )
		{
			var installed = ModelCatalog.IsInstalled( Home, item.Id );
			var size = item.ApproxBytes >= 1_000_000_000 ? $"{item.ApproxBytes / 1e9:0.0} GB" : $"{item.ApproxBytes / 1e6:0} MB";
			var row = new Grid { ColumnDefinitions = new ColumnDefinitions( "24,260,*,Auto" ), Margin = new Thickness( 0, 1 ) };
			row.Children.Add( new TextBlock { Text = installed ? "✓" : "·", Foreground = installed ? Brushes.LightGreen : Brushes.Gray, VerticalAlignment = VerticalAlignment.Center } );
			var name = new TextBlock { Text = $"{item.Name}{(item.Required ? " (needed)" : "")}", VerticalAlignment = VerticalAlignment.Center };
			Grid.SetColumn( name, 1 );
			row.Children.Add( name );
			var purpose = new TextBlock { Text = $"{item.Purpose} {size}", Opacity = 0.7, FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
			Grid.SetColumn( purpose, 2 );
			row.Children.Add( purpose );
			if ( !installed )
			{
				var id = item.Id;
				var get = Busy( Ui.Button( "Download", () => _ = Work( "Download", c => DownloadOne( ModelCatalog.Get( id ), c ) ) ) );
				get.Margin = new Thickness( 8, 0, 0, 0 );
				Grid.SetColumn( get, 3 );
				row.Children.Add( get );
			}
			_models.Children.Add( row );
		}
		_ffmpegText.Text = FfmpegSetup.Find( Home ) is string ff ? $"Installed: {ff}" : "Not installed yet.";
		_main.EncoderChanged();
		_claudeText.Text = !File.Exists( HelperExe )
			? "The helper (CSArtMakerMcp.exe) is missing next to this app."
			: ClaudeConnect.IsConnected( HelperExe ) ? "Connected. Claude can use CS Art Maker on this PC." : "Not connected yet.";
	}

	async Task ChangeHome()
	{
		var folder = await Ui.PickFolder( this, "Where should CS Art Maker keep its models and pictures? (about 8 GB)" );
		if ( folder is null )
			return;
		ArtHome.Remember( folder );
		_main.Open( new ArtHome( folder ) );
	}

	async Task ChangeGame()
	{
		var folder = await Ui.PickFolder( this, "The chaos_spells game folder" );
		if ( folder is null )
			return;
		if ( !Directory.Exists( Path.Combine( folder, "Assets", "cards" ) ) )
		{
			_status.Text = "That folder has no Assets/cards in it.";
			return;
		}
		var settings = ArtSettings.Load( Home );
		settings.GameFolder = folder;
		settings.Save( Home );
		Refresh();
		_main.GameChanged();
		_ = Task.Run( Studio.AddMissingCardRefs );
	}

	async Task Work( string what, Func<CancellationToken, Task<string>> work )
	{
		if ( _running is not null )
			return;
		_running = new CancellationTokenSource();
		foreach ( var b in _busyButtons )
			b.IsEnabled = false;
		_status.Text = what + "...";
		_progress.Value = 0;
		try
		{
			var token = _running.Token;
			_status.Text = await Task.Run( () => work( token ) );
		}
		catch ( OperationCanceledException )
		{
			_status.Text = "Cancelled. Downloads pick up where they stopped next time.";
		}
		catch ( Exception e )
		{
			_status.Text = $"{what} failed: {e.Message}";
			Home.Log( what + ": " + e );
			Crash.Report( what, e );
		}
		finally
		{
			_running.Dispose();
			_running = null;
			Refresh();
			foreach ( var b in _busyButtons )
				b.IsEnabled = true;
		}
	}

	IProgress<DownloadProgress> DownloadProgress() => new UiProgress<DownloadProgress>( p =>
	{
		_progress.Value = p.Fraction;
		_status.Text = p.ToString();
	} );

	async Task<string> InstallFfmpeg( CancellationToken cancel )
	{
		await FfmpegSetup.Install( Home, DownloadProgress(), cancel );
		return "Video encoder installed. Cut-ins are ready.";
	}

	async Task<string> InstallEngine( CancellationToken cancel )
	{
		var release = await EngineSetup.Install( Home, DownloadProgress(), cancel );
		var settings = ArtSettings.Load( Home );
		settings.EngineTag = release.Tag;
		settings.Save( Home );
		return $"Engine {release.Tag} installed.";
	}

	async Task<string> DownloadModels( bool requiredOnly, CancellationToken cancel )
	{
		var count = 0;
		foreach ( var item in ModelCatalog.All.Where( m => !requiredOnly || m.Required ) )
		{
			if ( ModelCatalog.IsInstalled( Home, item.Id ) )
				continue;
			await DownloadOne( item, cancel );
			count++;
		}
		if ( !EngineSetup.IsInstalled( Home ) )
			await InstallEngine( cancel );
		if ( !requiredOnly && !FfmpegSetup.IsInstalled( Home ) )
		{
			await FfmpegSetup.Install( Home, DownloadProgress(), cancel );
			count++;
		}
		return count == 0 ? "Everything asked for is already here." : $"Downloaded {count} file(s).";
	}

	async Task<string> DownloadOne( ModelItem item, CancellationToken cancel )
	{
		await ModelCatalog.Download( Home, item, DownloadProgress(), cancel );
		return $"{item.Name} downloaded.";
	}

	async Task<string> TestSpeed( CancellationToken cancel )
	{
		var progress = new UiProgress<EngineProgress>( p =>
		{
			if ( p.Steps > 0 )
			{
				_progress.Value = (double)p.Step / p.Steps;
				_status.Text = $"Test picture: step {p.Step}/{p.Steps}";
			}
			else if ( !string.IsNullOrWhiteSpace( p.Stage ) )
				_status.Text = "Test picture: " + p.Stage;
		} );
		var result = await Studio.Create( new CreateRequest
		{
			Description = "a lone knight on a cliff above a stormy sea, glowing sword raised",
			Mastery = "Storm",
			Characters = new List<string>(),
			Count = 1,
			Seed = 1,
		}, progress, cancel );
		if ( result.Records.Count == 0 )
			return "The test failed:\n" + EngineRunner.Tail( result.EngineLog, 10 ) + (result.Warnings.Count > 0 ? "\n" + string.Join( "\n", result.Warnings ) : "");
		return $"Works. One picture took {result.Took.TotalSeconds:0} s. It is in the Create tab's gallery.";
	}

	void ConnectClaude()
	{
		if ( !File.Exists( HelperExe ) )
		{
			_claudeText.Text = "The helper (CSArtMakerMcp.exe) is missing next to this app; re-extract the zip.";
			return;
		}
		try
		{
			var backup = ClaudeConnect.Connect( HelperExe, Home.Root );
			_claudeText.Text = "Connected. Restart the Claude desktop app (quit it from the tray) to load it." + (backup is null ? "" : $"\nOld config backed up to {backup}");
		}
		catch ( Exception e )
		{
			_claudeText.Text = "Could not connect: " + e.Message;
		}
	}
}
