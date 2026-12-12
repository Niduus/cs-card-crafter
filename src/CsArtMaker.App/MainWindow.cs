// Copyright (c) 2026 Niduus. All rights reserved.
using System.Reflection;
using Avalonia.Controls;
using CsArtMaker.Setup;

namespace CsArtMaker.App;

public sealed class MainWindow : Window
{
	public Studio Studio { get; private set; }
	readonly TabControl _tabs;
	CreateTab _create;
	CharactersTab _characters;
	SetupTab _setup;
	SettingsTab _settings;
	CutInTab _cutins;
	SceneTab _scenes;

	public MainWindow( ArtHome home )
	{
		var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString( 3 ) ?? "";
		Title = $"CS Art Maker {version}";
		Width = 1400;
		Height = 900;
		MinWidth = 1000;
		MinHeight = 640;
		_tabs = new TabControl();
		Content = _tabs;
		// Never taller or wider than the screen (minus the taskbar): a window running off the bottom hides the end of
		// every page with nothing to scroll (seen on Setup at 125% display scaling).
		Opened += ( _, _ ) => FitToScreen();
		// Back on Create, show the quality chosen on the Settings tab.
		_tabs.SelectionChanged += ( _, e ) =>
		{
			if ( e.Source == _tabs && _tabs.SelectedIndex == 0 )
				_create?.ReloadQuality();
		};
		Open( home );
	}

	/// <summary>Opens (or re-opens, after the folder changes) the Art Maker folder and rebuilds the tabs.</summary>
	public void Open( ArtHome home )
	{
		Studio = new Studio( home );
		home.Log( "app opened" );
		_create = new CreateTab( this );
		_characters = new CharactersTab( this );
		_setup = new SetupTab( this );
		_settings = new SettingsTab( this );
		_cutins = new CutInTab( this );
		_scenes = new SceneTab( this );
		_tabs.Items.Clear();
		_tabs.Items.Add( new TabItem { Header = "Create", Content = _create } );
		_tabs.Items.Add( new TabItem { Header = "Group scene", Content = _scenes } );
		_tabs.Items.Add( new TabItem { Header = "Characters", Content = _characters } );
		_tabs.Items.Add( new TabItem { Header = "Cut-ins", Content = _cutins } );
		_tabs.Items.Add( new TabItem { Header = "Settings", Content = _settings } );
		_tabs.Items.Add( new TabItem { Header = "Setup", Content = _setup } );
		// First run: nothing works without the engine and the main model, so start on Setup.
		_tabs.SelectedIndex = EngineSetup.IsInstalled( home ) && ModelCatalog.IsInstalled( home, ModelCatalog.Checkpoint ) ? 0 : 5;
		_ = Task.Run( () =>
		{
			try
			{
				var added = Studio.AddMissingCardRefs();
				if ( added > 0 )
					Avalonia.Threading.Dispatcher.UIThread.Post( _characters.Reload );
			}
			catch ( Exception e )
			{
				home.Log( "card refs: " + e.Message );
			}
		} );
	}

	public void ShowCreate() => _tabs.SelectedIndex = 0;

	/// <summary>Opens the Cut-ins tab with this picture as the character.</summary>
	public void ShowCutIn( Library.ArtRecord record )
	{
		_cutins.Use( record );
		_tabs.SelectedIndex = 3;
	}

	public void EncoderChanged() => _cutins?.ShowEncoder();

	public void CharactersChanged() => _create?.ReloadCharacters();

	public void GameChanged() => _create?.ReloadCards();

	void FitToScreen()
	{
		var screen = Screens.ScreenFromWindow( this ) ?? Screens.Primary;
		if ( screen is null )
			return;
		var area = screen.WorkingArea;
		var scale = screen.Scaling <= 0 ? 1 : screen.Scaling;
		var maxW = area.Width / scale;
		var maxH = area.Height / scale;
		MinWidth = Math.Min( MinWidth, maxW );
		MinHeight = Math.Min( MinHeight, maxH );
		if ( WindowState == WindowState.Normal && (Width > maxW || Height > maxH) )
		{
			Width = Math.Min( Width, maxW );
			Height = Math.Min( Height, maxH - 32 );
			Position = new Avalonia.PixelPoint( area.X + (int)((area.Width - Width * scale) / 2), area.Y );
		}
	}
}
