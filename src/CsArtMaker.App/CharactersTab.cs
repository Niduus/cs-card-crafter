// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CsArtMaker.Characters;
using CsArtMaker.Prompting;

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
	readonly TextBox _lora = Ui.Box( "Optional: a trained LoRA file for this character" );
	readonly Slider _refStrength = new() { Minimum = 0.1, Maximum = 1.0, Value = 0.6 };
	readonly StackPanel _notes = new() { Spacing = 2 };
	readonly TextBox _newNote = Ui.Box( "Add a correction, e.g. the crossguard prongs curve down, not up" );
	readonly WrapPanel _refs = new();
	readonly TextBlock _status = Ui.Hint( "" );
	CharacterSheet _sheet;

	public CharactersTab( MainWindow main )
	{
		_main = main;
		ColumnDefinitions = new ColumnDefinitions( "270,*" );
		Margin = new Thickness( 8 );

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
		form.Children.Add( Ui.Labelled( "About", _about ) );
		form.Children.Add( Ui.Heading( "Look" ) );
		form.Children.Add( _look );
		form.Children.Add( Ui.Heading( "Must always" ) );
		form.Children.Add( _must );
		form.Children.Add( Ui.Heading( "Never" ) );
		form.Children.Add( _never );
		form.Children.Add( Ui.Heading( "Reference pictures" ) );
		form.Children.Add( Ui.Hint( "Ticked pictures are shown to the model so the character stays on-model. Close-ups (like a sword) work best unticked unless the scene is about them." ) );
		form.Children.Add( Ui.Row( Ui.Button( "Add picture...", () => _ = AddPicture() ), Ui.Button( "Add card art", AddCardArt ) ) );
		form.Children.Add( _refs );
		form.Children.Add( Ui.Labelled( "Likeness", _refStrength ) );
		form.Children.Add( Ui.Labelled( "LoRA", _lora ) );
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
		_lora.Text = sheet.Lora;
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
		_sheet.Lora = _lora.Text?.Trim() ?? "";
		_sheet.RefStrength = Math.Round( _refStrength.Value, 2 );
	}

	void Save()
	{
		if ( _sheet is null || string.IsNullOrWhiteSpace( _name.Text ) )
			return;
		ReadForm();
		if ( string.IsNullOrWhiteSpace( _sheet.Id ) )
			_sheet.Id = CharacterSheet.Slug( _sheet.Name );
		Studio.Characters.Save( _sheet );
		_status.Text = "Saved.";
		Reload();
		_main.CharactersChanged();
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
}
