// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CsArtMaker.Prompting;

namespace CsArtMaker.App;

/// <summary>Small builders so the tabs read as layouts, not boilerplate.</summary>
static class Ui
{
	public static TextBlock Heading( string text ) => new()
	{
		Text = text,
		FontSize = 15,
		FontWeight = FontWeight.SemiBold,
		Margin = new Thickness( 0, 10, 0, 4 ),
	};

	public static TextBlock Hint( string text ) => new()
	{
		Text = text,
		Opacity = 0.7,
		FontSize = 12,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness( 0, 2, 0, 4 ),
	};

	/// <summary>The app's built-in limits, folded away until opened (Create tab, Group scene tab).</summary>
	public static Expander LimitsPanel( bool open = false ) => new()
	{
		Header = $"App limits ({Limits.All.Count}, always on)",
		IsExpanded = open,
		HorizontalAlignment = HorizontalAlignment.Stretch,
		Margin = new Thickness( 0, 2, 0, 4 ),
		Content = LimitsList(),
	};

	/// <summary>Each limit: its name, the rule, and what the app does about it.</summary>
	public static StackPanel LimitsList()
	{
		var list = new StackPanel { Spacing = 6 };
		foreach ( var l in Limits.All )
		{
			var block = new StackPanel();
			block.Children.Add( new TextBlock { Text = l.Name, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap } );
			block.Children.Add( new TextBlock { Text = l.Rule, FontSize = 12, TextWrapping = TextWrapping.Wrap } );
			block.Children.Add( new TextBlock { Text = l.What, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap } );
			list.Children.Add( block );
		}
		return list;
	}

	public static TextBox Box( string watermark = "", bool multiline = false, double height = double.NaN ) => new()
	{
		Watermark = watermark,
		AcceptsReturn = multiline,
		TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
		MinHeight = double.IsNaN( height ) ? 0 : height,
		Margin = new Thickness( 0, 2 ),
	};

	public static Button Button( string text, Action click, string tip = null )
	{
		var b = new Button { Content = text, Margin = new Thickness( 0, 2, 6, 2 ) };
		b.Click += ( _, _ ) => click();
		if ( tip is not null )
			ToolTip.SetTip( b, tip );
		return b;
	}

	public static StackPanel Row( params Control[] children )
	{
		var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness( 0, 2 ) };
		row.Children.AddRange( children );
		return row;
	}

	public static Control Labelled( string label, Control control, double labelWidth = 110 )
	{
		var grid = new Grid { ColumnDefinitions = new ColumnDefinitions( $"{labelWidth},*" ), Margin = new Thickness( 0, 2 ) };
		var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
		grid.Children.Add( text );
		Grid.SetColumn( control, 1 );
		grid.Children.Add( control );
		return grid;
	}

	public static Bitmap Thumb( string path, int width )
	{
		try
		{
			using var stream = File.OpenRead( path );
			return Bitmap.DecodeToWidth( stream, width, BitmapInterpolationMode.MediumQuality );
		}
		catch ( Exception )
		{
			return null;
		}
	}

	public static Bitmap Load( string path )
	{
		try
		{
			using var stream = File.OpenRead( path );
			return new Bitmap( stream );
		}
		catch ( Exception )
		{
			return null;
		}
	}

	public static async Task<string> PickPicture( Visual from, string title )
	{
		var top = TopLevel.GetTopLevel( from );
		if ( top is null )
			return null;
		var files = await top.StorageProvider.OpenFilePickerAsync( new FilePickerOpenOptions
		{
			Title = title,
			AllowMultiple = false,
			FileTypeFilter = new[] { new FilePickerFileType( "Pictures" ) { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp" } } },
		} );
		return files.Count > 0 ? files[0].TryGetLocalPath() : null;
	}

	public static async Task<string> PickFolder( Visual from, string title )
	{
		var top = TopLevel.GetTopLevel( from );
		if ( top is null )
			return null;
		var folders = await top.StorageProvider.OpenFolderPickerAsync( new FolderPickerOpenOptions { Title = title, AllowMultiple = false } );
		return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
	}

	public static void OpenInExplorer( string path )
	{
		try
		{
			System.Diagnostics.Process.Start( new System.Diagnostics.ProcessStartInfo { FileName = path, UseShellExecute = true } );
		}
		catch ( Exception )
		{
			// Nothing to open with on this system.
		}
	}

	public static List<string> Lines( string text ) =>
		(text ?? "").Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries ).ToList();

	public static List<string> Commas( string text ) =>
		(text ?? "").Split( ',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries ).ToList();
}
