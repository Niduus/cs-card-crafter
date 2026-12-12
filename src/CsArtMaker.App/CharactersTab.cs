// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CsArtMaker.Characters;
using CsArtMaker.Library;
using CsArtMaker.Prompting;
using CsArtMaker.Setup;

namespace CsArtMaker.App;

/// <summary>
/// Character sheets: how each of our characters looks, what must always be true (the swords!), what must never
/// appear, notes from past corrections, and the reference pictures that keep them on-model.
/// </summary>
public sealed class CharactersTab : Grid
{
	readonly MainWindow _main;
	Studio Studio => _main.Studio;

	readonly ListBox _list = new();
	readonly TextBox _name = Ui.Box();
	readonly TextBox _aliases = Ui.Box( "Other names, comma separated" );
	readonly TextBox _cards = Ui.Box( "Card names with their art, comma separated" );
	readonly TextBox _mastery = Ui.Box( "e.g. Embraced" );
	readonly TextBox _about = Ui.Box( "Who they are (for you; not sent to the model)", true, 50 );
	readonly TextBox _look = Ui.Box( "How they look: body, clothes, colours, weapon", true, 90 );
	readonly TextBox _must = Ui.Box( "One rule per line, e.g. black greatsword with hooked claw crossguard", true, 90 );
	readonly TextBox _never = Ui.Box( "One per line, e.g. wings", true, 60 );
	readonly TextBox _locks = Ui.Box( "One lock per line: part = how it must look | drifts it must never show. e.g. eyes = vivid crimson red eyes | amber eyes, orange eyes", true, 90 );
	readonly TextBlock _autoLocks = Ui.Hint( "" );
	readonly TextBox _lora = Ui.Box( "Optional: a trained LoRA file for this character" );
	readonly TextBox _parts = Ui.Box( "One part per line: Name (group): note; note. Groups: armour (default), body, detail, weapon. e.g. Dome guard pauldrons: Hemispherical black dome; Maledictus curse veins", true, 140 );
	readonly TextBox _palette = Ui.Box( "One colour per line: Name #RRGGBB, e.g. Lime-green #8FC020", true, 90 );
	readonly ComboBox _designStatus = new() { ItemsSource = new[] { "Draft", "Approved" }, SelectedIndex = 0 };
	readonly TextBlock _designText = Ui.Hint( "" );
	readonly TextBox _combines = Ui.Box( "Fusion or Inspired forms: who they combine, comma separated (e.g. Nyxara the Maledictus, Yharon)" );
	readonly TextBlock _trainText = Ui.Hint( "" );
	readonly LiveTracker _trainTracker = new();
	readonly List<Button> _trainButtons = new();
	Button _trainCancel;
	CancellationTokenSource _training;
	readonly Slider _refStrength = new() { Minimum = 0.1, Maximum = 1.0, Value = 0.6 };
	readonly StackPanel _notes = new() { Spacing = 2 };
	readonly TextBox _newNote = Ui.Box( "Add a correction, e.g. the crossguard prongs curve down, not up" );
	readonly WrapPanel _refs = new();
	readonly TextBlock _status = Ui.Hint( "" );
	CharacterSheet _sheet;

	// Sheet pictures
	readonly List<(CheckBox Box, SheetView View)> _views = new();
	readonly NumericUpDown _sheetCount = new() { Minimum = 1, Maximum = 4, Value = 1, Increment = 1, FormatString = "0" };
	readonly TextBox _sheetExtra = Ui.Box( "Try a change, e.g. spiked silver pauldrons, longer cape" );
	readonly CheckBox _sheetDraft = new() { Content = "Rough drafts (seconds each, needs the LCM download)" };
	readonly CheckBox _sheetFromArt = new() { Content = "Start from their card art (keeps their real look)", IsChecked = true };
	readonly Button _sheetMake;
	readonly Button _sheetCancel;
	readonly LiveTracker _sheetTracker = new();
	readonly WrapPanel _sheetResults = new();
	CancellationTokenSource _sheetRun;

	public CharactersTab( MainWindow main )
	{
		_main = main;
		ColumnDefinitions = new ColumnDefinitions( "270,*" );
		Margin = new Thickness( 8 );
		_look.TextChanged += ( _, _ ) => ShowAutoLocks();
		_must.TextChanged += ( _, _ ) => ShowAutoLocks();
		_locks.TextChanged += ( _, _ ) => ShowAutoLocks();

		var left = new DockPanel { Margin = new Thickness( 0, 0, 10, 0 ) };
		var newButton = Ui.Button( "New character", NewSheet );
		DockPanel.SetDock( newButton, Dock.Bottom );
		left.Children.Add( newButton );
		left.Children.Add( _list );
		_list.SelectionChanged += ( _, _ ) =>
		{
			if ( _list.SelectedItem is ListBoxItem { Tag: CharacterSheet s } )
				Show( s );
		};
		Children.Add( left );

		var form = new StackPanel { Spacing = 2, Margin = new Thickness( 0, 0, 12, 0 ) };
		form.Children.Add( Ui.Labelled( "Name", _name ) );
		form.Children.Add( Ui.Labelled( "Also called", _aliases ) );
		form.Children.Add( Ui.Labelled( "Cards", _cards ) );
		form.Children.Add( Ui.Labelled( "Mastery", _mastery ) );
		form.Children.Add( Ui.Labelled( "Combines", _combines ) );
		form.Children.Add( Ui.Labelled( "About", _about ) );
		form.Children.Add( Ui.Heading( "Look" ) );
		form.Children.Add( _look );
		form.Children.Add( Ui.Heading( "Must always" ) );
		form.Children.Add( _must );
		form.Children.Add( Ui.Heading( "Never" ) );
		form.Children.Add( _never );
		form.Children.Add( Ui.Heading( "Design locks" ) );
		form.Children.Add( Ui.Hint( "Parts held exactly as designed in every picture. Parts with a colour in the look are locked automatically (listed below); type a lock to replace one or add more. The weapon's colours never bleed onto armour, and with no weapon in the picture none of its colour, glow or lightning shows." ) );
		form.Children.Add( _locks );
		form.Children.Add( _autoLocks );
		form.Children.Add( Ui.Heading( "Design sheet" ) );
		form.Children.Add( Ui.Hint( "Every detail of the design, in the house sheet format: front, 3/4, side and back views, portrait and eye, each armour piece with notes, the weapon, and the palette. Pictures come from the reference pictures (name what they show, e.g. \"side view\", \"gauntlets up close\"); an empty slot names what is missing." ) );
		form.Children.Add( Ui.Labelled( "Status", _designStatus ) );
		form.Children.Add( Ui.Labelled( "Parts", _parts ) );
		form.Children.Add( Ui.Labelled( "Palette", _palette ) );
		form.Children.Add( Ui.Row( Ui.Button( "Make design sheet picture", MakeDesignSheet ) ) );
		form.Children.Add( _designText );
		form.Children.Add( Ui.Heading( "Reference pictures" ) );
		form.Children.Add( Ui.Hint( "Ticked pictures are shown to the model so the character stays on-model. Close-ups (like a sword) work best unticked unless the scene is about them." ) );
		form.Children.Add( Ui.Row( Ui.Button( "Add picture...", () => _ = AddPicture() ), Ui.Button( "Add card art", AddCardArt ) ) );
		form.Children.Add( _refs );
		form.Children.Add( Ui.Labelled( "Likeness", _refStrength ) );
		form.Children.Add( Ui.Labelled( "LoRA", _lora ) );
		form.Children.Add( Ui.Heading( "Sheet pictures" ) );
		form.Children.Add( Ui.Hint( "Quick plain-background views of this character, about a minute each with no finishing. Use them to settle a look (or try an armour change) before a full scene, and keep the good ones as reference pictures." ) );
		var viewRow = new WrapPanel();
		foreach ( var view in SheetViews.All )
		{
			var box = new CheckBox { Content = view.Name, Margin = new Thickness( 0, 0, 12, 0 ), IsChecked = view.Id is "front" or "back" or "face" };
			_views.Add( (box, view) );
			viewRow.Children.Add( box );
		}
		form.Children.Add( viewRow );
		form.Children.Add( Ui.Labelled( "Per view", _sheetCount ) );
		form.Children.Add( Ui.Labelled( "Change to try", _sheetExtra ) );
		form.Children.Add( _sheetFromArt );
		form.Children.Add( _sheetDraft );
		_sheetMake = Ui.Button( "Make sheet pictures", () => _ = MakeSheet() );
		_sheetMake.Classes.Add( "accent" );
		_sheetCancel = Ui.Button( "Cancel", () => _sheetRun?.Cancel() );
		_sheetCancel.IsEnabled = false;
		form.Children.Add( Ui.Row( _sheetMake, _sheetCancel ) );
		form.Children.Add( _sheetTracker );
		form.Children.Add( _sheetResults );
		form.Children.Add( Ui.Heading( "Training (makes them look like themselves)" ) );
		form.Children.Add( Ui.Hint( "Teaches the model this character from their reference pictures (card art first, plus sheet pictures you kept), on this PC only. Runs on the processor: a few hours per character, so start it before bed. Leave the app open; the PC stays usable." ) );
		var setup = Ui.Button( "Set up trainer (once, about 1.5 GB)", () => _ = Training( "Setting up the trainer", SetUpTrainer ) );
		var trainOne = Ui.Button( "Train this character", () => _ = Training( "Training", c => TrainNow( new List<string> { _sheet.Name }, c ) ) );
		var quick = Ui.Button( "Quick pilot (800 steps, about half the time)", () => _ = Training( "Training", c => TrainNow( new List<string> { _sheet.Name }, c, 800 ) ) );
		var trainAll = Ui.Button( "Train all new characters", () => _ = Training( "Training", c => TrainNow( new List<string> { "all" }, c ) ) );
		_trainButtons.AddRange( new[] { setup, trainOne, quick, trainAll } );
		_trainCancel = Ui.Button( "Pause", () => _training?.Cancel() );
		_trainCancel.IsEnabled = false;
		form.Children.Add( Ui.Row( setup, trainOne, quick, trainAll, _trainCancel ) );
		form.Children.Add( Ui.Hint( "Train all new characters trains everyone without a LoRA, one after another, and skips anyone already trained. Progress is saved every 25 steps (about 5 minutes): press Pause, close the app or turn the PC off, and the next Train continues where it stopped. Test pictures (same prompt and seed each time, no reference pictures) are painted at 25, 50, 75 and 100% and appear in the library. New reference pictures start that character over." ) );
		form.Children.Add( _trainText );
		form.Children.Add( _trainTracker );
		form.Children.Add( Ui.Heading( "Notes and corrections" ) );
		form.Children.Add( _notes );
		var noteRow = new Grid { ColumnDefinitions = new ColumnDefinitions( "*,Auto" ) };
		noteRow.Children.Add( _newNote );
		var addNote = Ui.Button( "Add note", AddNote );
		Grid.SetColumn( addNote, 1 );
		noteRow.Children.Add( addNote );
		form.Children.Add( noteRow );
		form.Children.Add( new Separator { Margin = new Thickness( 0, 8 ) } );
		form.Children.Add( Ui.Row( Ui.Button( "Save", Save ), Ui.Button( "Show folder", () => { if ( _sheet is not null ) Ui.OpenInExplorer( Studio.Characters.RefsFolder( _sheet.Id ) ); } ) ) );
		form.Children.Add( _status );
		var scroll = new ScrollViewer { Content = form };
		Ui.Scrolls( scroll );
		Grid.SetColumn( scroll, 1 );
		Children.Add( scroll );

		Reload();
	}

	public void Reload()
	{
		var keep = _sheet?.Id;
		_list.Items.Clear();
		foreach ( var sheet in Studio.Characters.All() )
		{
			var item = new ListBoxItem { Content = sheet.Name, Tag = sheet };
			_list.Items.Add( item );
			if ( sheet.Id == keep || (keep is null && _list.SelectedItem is null) )
				_list.SelectedItem = item;
		}
	}

	void Show( CharacterSheet sheet )
	{
		_sheet = sheet;
		_name.Text = sheet.Name;
		_aliases.Text = string.Join( ", ", sheet.Aliases );
		_cards.Text = string.Join( ", ", sheet.Cards );
		_mastery.Text = sheet.Mastery;
		_about.Text = sheet.About;
		_look.Text = sheet.Look;
		_must.Text = string.Join( "\n", sheet.Must );
		_never.Text = string.Join( "\n", sheet.Never );
		_locks.Text = string.Join( "\n", (sheet.Locks ?? new()).Select( DesignLocks.ToLine ) );
		ShowAutoLocks();
		_lora.Text = sheet.Lora;
		_combines.Text = string.Join( ", ", sheet.Combines );
		_parts.Text = DesignSheet.WriteParts( sheet.Parts );
		_palette.Text = DesignSheet.WritePalette( sheet.Palette );
		_designStatus.SelectedIndex = (sheet.Status ?? "").Equals( "Approved", StringComparison.OrdinalIgnoreCase ) ? 1 : 0;
		_designText.Text = "";
		ShowTraining();
		_refStrength.Value = sheet.RefStrength;
		ShowNotes();
		ShowRefs();
		_status.Text = $"Last changed {sheet.Updated:MMM d, HH:mm}.";
	}

	void ShowNotes()
	{
		_notes.Children.Clear();
		if ( _sheet.Notes.Count == 0 )
			_notes.Children.Add( Ui.Hint( "No notes yet." ) );
		foreach ( var note in _sheet.Notes )
		{
			var active = new CheckBox { IsChecked = note.Active, Content = new TextBlock { Text = $"{note.When:MMM d} {note.From}: {note.Text}", TextWrapping = TextWrapping.Wrap } };
			var n = note;
			active.IsCheckedChanged += ( _, _ ) => n.Active = active.IsChecked == true;
			ToolTip.SetTip( active, "Unticked notes are kept but no longer used." );
			_notes.Children.Add( active );
		}
	}

	void ShowRefs()
	{
		_refs.Children.Clear();
		foreach ( var r in _sheet.Refs )
		{
			var thumb = Ui.Thumb( Studio.Characters.RefPath( _sheet, r ), 180 );
			var use = new CheckBox { IsChecked = r.UseAsReference, Content = new TextBlock { Text = r.Shows, FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = 150 } };
			var reference = r;
			use.IsCheckedChanged += ( _, _ ) => reference.UseAsReference = use.IsChecked == true;
			var remove = Ui.Button( "Remove", () =>
			{
				_sheet.Refs.Remove( reference );
				ShowRefs();
			} );
			remove.FontSize = 11;
			_refs.Children.Add( new Border
			{
				Margin = new Thickness( 0, 4, 8, 4 ),
				Padding = new Thickness( 4 ),
				CornerRadius = new CornerRadius( 4 ),
				Background = new SolidColorBrush( Color.FromArgb( 40, 255, 255, 255 ) ),
				Child = new StackPanel { Width = 180, Children = { new Image { Source = thumb, MaxHeight = 140, Stretch = Stretch.Uniform }, use, remove } },
			} );
		}
		if ( _sheet.Refs.Count == 0 )
			_refs.Children.Add( Ui.Hint( "No pictures yet. Add card art, or a picture you made." ) );
	}

	void ReadForm()
	{
		_sheet.Name = _name.Text?.Trim() ?? _sheet.Name;
		_sheet.Aliases = Ui.Commas( _aliases.Text );
		_sheet.Cards = Ui.Commas( _cards.Text );
		_sheet.Mastery = _mastery.Text?.Trim() ?? "";
		_sheet.About = _about.Text?.Trim() ?? "";
		_sheet.Look = _look.Text?.Trim() ?? "";
		_sheet.Must = Ui.Lines( _must.Text );
		_sheet.Never = Ui.Lines( _never.Text );
		_sheet.Locks = DesignLocks.FromLines( Ui.Lines( _locks.Text ) );
		_sheet.Lora = _lora.Text?.Trim() ?? "";
		_sheet.Combines = Ui.Commas( _combines.Text );
		// Keep each part's picture choice when its name stays the same.
		var oldPictures = _sheet.Parts.GroupBy( p => p.Name, StringComparer.OrdinalIgnoreCase ).ToDictionary( g => g.Key, g => g.First().Picture, StringComparer.OrdinalIgnoreCase );
		_sheet.Parts = DesignSheet.ParseParts( _parts.Text );
		foreach ( var p in _sheet.Parts )
			if ( oldPictures.TryGetValue( p.Name, out var pic ) )
				p.Picture = pic;
		_sheet.Palette = DesignSheet.ParsePalette( _palette.Text );
		_sheet.Status = _designStatus.SelectedIndex == 1 ? "Approved" : "Draft";
		_sheet.RefStrength = Math.Round( _refStrength.Value, 2 );
	}

	void MakeDesignSheet()
	{
		if ( _sheet is null || string.IsNullOrWhiteSpace( _name.Text ) )
			return;
		try
		{
			Save();
			var record = Studio.MakeDesignSheet( _sheet.Name );
			var path = Studio.Library.Resolve( record.Id );
			_designText.Text = $"Saved to the library: {path}";
			Ui.OpenInExplorer( path );
		}
		catch ( Exception e )
		{
			_designText.Text = e.Message;
		}
	}

	void Save()
	{
		if ( _sheet is null || string.IsNullOrWhiteSpace( _name.Text ) )
			return;
		ReadForm();
		var isNew = string.IsNullOrWhiteSpace( _sheet.Id );
		if ( isNew )
			_sheet.Id = CharacterSheet.Slug( _sheet.Name );
		Studio.Characters.Save( _sheet );
		_status.Text = "Saved.";
		Reload();
		_main.CharactersChanged();
		// A new character gets sheet pictures right away (front, back, face), so they have a look to keep.
		if ( isNew && !string.IsNullOrWhiteSpace( _sheet.Look ) && EngineSetup.IsInstalled( Studio.Home ) && ModelCatalog.IsInstalled( Studio.Home, ModelCatalog.Checkpoint ) )
		{
			_status.Text = "Saved. Making their first sheet pictures below; keep the ones that look right.";
			_ = MakeSheet();
		}
	}

	void ShowTraining()
	{
		if ( _sheet is null )
			return;
		var ready = CsArtMaker.Training.LocalTrainer.IsInstalled( Studio.Home );
		var trained = !string.IsNullOrWhiteSpace( _sheet.Lora ) && File.Exists( _sheet.Lora );
		_trainText.Text = (ready ? "Trainer ready. " : "Trainer not set up yet. ")
			+ (trained ? $"{_sheet.Name} has a trained LoRA (word: {_sheet.LoraTrigger}); it is used in every picture of them." : $"{_sheet.Name} is not trained yet ({_sheet.Refs.Count} reference pictures).");
	}

	async Task<string> SetUpTrainer( CancellationToken cancel )
	{
		var progress = new UiProgress<string>( line => _trainTracker.Text = line );
		await CsArtMaker.Training.LocalTrainer.Install( Studio.Home, progress, cancel );
		return "Trainer ready.";
	}

	async Task<string> TrainNow( List<string> names, CancellationToken cancel, int? steps = null )
	{
		if ( !CsArtMaker.Training.LocalTrainer.IsInstalled( Studio.Home ) )
			return "Set up the trainer first.";
		if ( names.Count == 1 && names[0] != "all" )
		{
			ReadForm();
			Studio.Characters.Save( _sheet );
		}
		var progress = _trainTracker.Start( "Training" );
		var result = await Task.Run( () => Studio.TrainCharacters( names, progress, cancel, steps ) );
		return result.Warnings.Count > 0 ? string.Join( "\n", result.Warnings ) : "Nothing to train.";
	}

	async Task Training( string what, Func<CancellationToken, Task<string>> work )
	{
		if ( _training is not null )
			return;
		if ( _sheet is null || string.IsNullOrWhiteSpace( _sheet.Id ) )
		{
			_trainText.Text = "Save the character first.";
			return;
		}
		_training = new CancellationTokenSource();
		foreach ( var b in _trainButtons )
			b.IsEnabled = false;
		_trainCancel.IsEnabled = true;
		_trainTracker.Start( what );
		try
		{
			var token = _training.Token;
			_trainTracker.Stop( await work( token ) );
		}
		catch ( OperationCanceledException )
		{
			_trainTracker.Stop( "Stopped. Characters that finished keep their LoRA.", false );
		}
		catch ( Exception e )
		{
			_trainTracker.Stop( e.Message, false );
			Studio.Home.Log( what + ": " + e );
		}
		finally
		{
			_training.Dispose();
			_training = null;
			foreach ( var b in _trainButtons )
				b.IsEnabled = true;
			_trainCancel.IsEnabled = false;
			var keep = _sheet?.Name;
			Reload();
			if ( keep is not null && Studio.Characters.Find( keep ) is CharacterSheet fresh )
				Show( fresh );
		}
	}

	async Task MakeSheet()
	{
		if ( _sheet is null || string.IsNullOrWhiteSpace( _sheet.Id ) )
		{
			_sheetTracker.Text = "Save the character first.";
			return;
		}
		if ( _sheetRun is not null )
			return;
		var views = _views.Where( v => v.Box.IsChecked == true ).Select( v => v.View.Id ).ToList();
		if ( views.Count == 0 )
		{
			_sheetTracker.Text = "Tick at least one view.";
			return;
		}
		var request = new SheetRequest
		{
			Character = _sheet.Name,
			Views = views,
			Count = (int)(_sheetCount.Value ?? 1),
			Extra = _sheetExtra.Text?.Trim() ?? "",
			Draft = _sheetDraft.IsChecked == true,
			FromCardArt = _sheetFromArt.IsChecked == true,
		};
		_sheetRun = new CancellationTokenSource();
		_sheetMake.IsEnabled = false;
		_sheetCancel.IsEnabled = true;
		var progress = _sheetTracker.Start( $"Sheet pictures of {_sheet.Name}" );
		try
		{
			var token = _sheetRun.Token;
			var result = await Task.Run( () => Studio.MakeSheet( request, progress, token ) );
			var warnings = result.Warnings.Count > 0 ? "\n" + string.Join( "\n", result.Warnings ) : "";
			_sheetTracker.Stop( result.Records.Count > 0 ? $"Done: {result.Records.Count} picture(s).{warnings}" : $"Nothing was made.{warnings}", result.Records.Count > 0 );
			ShowSheetResults( result.Records );
		}
		catch ( OperationCanceledException )
		{
			_sheetTracker.Stop( "Cancelled.", false );
		}
		catch ( Exception e )
		{
			_sheetTracker.Stop( e.Message, false );
			Studio.Home.Log( "sheet: " + e );
		}
		finally
		{
			_sheetRun.Dispose();
			_sheetRun = null;
			_sheetMake.IsEnabled = true;
			_sheetCancel.IsEnabled = false;
		}
	}

	void ShowSheetResults( List<ArtRecord> records )
	{
		_sheetResults.Children.Clear();
		foreach ( var record in records )
		{
			var r = record;
			var thumb = Ui.Thumb( Studio.Library.PngPath( r ), 220 );
			var keep = Ui.Button( "Keep as reference", () => { } );
			keep.Click += ( _, _ ) =>
			{
				Studio.KeepAsReference( r.Id, _sheet.Name );
				_sheet = Studio.Characters.Find( _sheet.Name ) ?? _sheet;
				ShowRefs();
				keep.IsEnabled = false;
				keep.Content = "Kept";
			};
			keep.FontSize = 11;
			_sheetResults.Children.Add( new Border
			{
				Margin = new Thickness( 0, 4, 8, 4 ),
				Padding = new Thickness( 4 ),
				CornerRadius = new CornerRadius( 4 ),
				Background = new SolidColorBrush( Color.FromArgb( 40, 255, 255, 255 ) ),
				Child = new StackPanel { Width = 220, Children = { new Image { Source = thumb, MaxHeight = 200, Stretch = Stretch.Uniform }, Ui.Hint( r.Description ), keep } },
			} );
		}
	}

	void NewSheet()
	{
		_list.SelectedItem = null;
		Show( new CharacterSheet { Name = "" } );
		_status.Text = "Fill in the name and look, then Save.";
	}

	void AddNote()
	{
		if ( _sheet is null || string.IsNullOrWhiteSpace( _newNote.Text ) || string.IsNullOrWhiteSpace( _sheet.Id ) )
		{
			_status.Text = string.IsNullOrWhiteSpace( _sheet?.Id ) ? "Save the character first." : "";
			return;
		}
		ReadForm();
		Studio.Characters.AddNote( _sheet, new Note { From = "Niduus", Text = _newNote.Text.Trim() } );
		_newNote.Text = "";
		ShowNotes();
		_status.Text = "Note saved. It is used in every picture of this character from now on.";
	}

	async Task AddPicture()
	{
		if ( _sheet is null || string.IsNullOrWhiteSpace( _sheet.Id ) )
		{
			_status.Text = "Save the character first.";
			return;
		}
		var path = await Ui.PickPicture( this, "Reference picture" );
		if ( path is null )
			return;
		ReadForm();
		Studio.Characters.AddRef( _sheet, path, null, Path.GetFileNameWithoutExtension( path ) );
		ShowRefs();
	}

	void AddCardArt()
	{
		if ( _sheet is null || string.IsNullOrWhiteSpace( _sheet.Id ) )
		{
			_status.Text = "Save the character first.";
			return;
		}
		ReadForm();
		var added = Studio.AddCardRefs( _sheet );
		if ( added > 0 )
			Studio.Characters.Save( _sheet );
		_status.Text = added > 0 ? $"Added {added} picture(s) from card art." : Studio.Game() is null ? "The game folder was not found (Setup tab)." : "Nothing new to add (check the Cards names).";
		ShowRefs();
	}

	/// <summary>Lists the locks in force for this sheet, automatic ones marked, as the look and locks are typed.</summary>
	void ShowAutoLocks()
	{
		if ( _sheet is null )
			return;
		var probe = new CharacterSheet { Look = _look.Text ?? "", Must = Ui.Lines( _must.Text ), Locks = DesignLocks.FromLines( Ui.Lines( _locks.Text ) ) };
		var lines = DesignLocks.Effective( probe ).Select( l => (l.Auto ? "auto: " : "typed: ") + DesignLocks.ToLine( l ) ).ToList();
		var bleed = DesignLocks.WeaponOnlyColours( probe );
		if ( bleed.Count > 0 )
			lines.Add( "weapon-only colours kept off the rest: " + string.Join( ", ", bleed ) );
		_autoLocks.Text = lines.Count > 0 ? "In force:\n" + string.Join( "\n", lines ) : "No locks yet: name colours in the look (e.g. crimson red eyes) or type one above.";
	}
}
