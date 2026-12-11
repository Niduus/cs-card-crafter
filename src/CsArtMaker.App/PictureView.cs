// Copyright (c) 2026 Niduus. All rights reserved.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CsArtMaker.Imaging;

namespace CsArtMaker.App;

public enum PictureMode { Look, MarkArea, CardFrame }

/// <summary>
/// Shows one picture, fitted. In MarkArea mode, drag boxes over what should be repainted (right click clears).
/// In CardFrame mode, a card-art-shaped frame shows what the card will use: drag to move it, scroll to zoom.
/// </summary>
public sealed class PictureView : Control
{
	Bitmap _bitmap;
	PictureMode _mode;
	readonly List<Rect> _areas = new();
	Point? _dragStart;
	Rect? _dragBox;

	public double FocusX { get; private set; } = 0.5;
	public double FocusY { get; private set; } = 0.5;
	public double Zoom { get; private set; } = 1.0;

	public event Action Changed;

	public PictureView()
	{
		ClipToBounds = true;
		Focusable = true;
	}

	public Bitmap Bitmap
	{
		get => _bitmap;
		set
		{
			_bitmap = value;
			_areas.Clear();
			FocusX = FocusY = 0.5;
			Zoom = 1.0;
			InvalidateVisual();
			Changed?.Invoke();
		}
	}

	public PictureMode Mode
	{
		get => _mode;
		set
		{
			_mode = value;
			Cursor = value == PictureMode.Look ? Cursor.Default : new Cursor( value == PictureMode.MarkArea ? StandardCursorType.Cross : StandardCursorType.SizeAll );
			InvalidateVisual();
		}
	}

	/// <summary>The marked areas as rect shapes in picture pixels.</summary>
	public List<Shape> AreaShapes => _areas.Select( a => new Shape { Kind = "rect", Points = new() { a.X, a.Y, a.Width, a.Height } } ).ToList();

	public bool HasAreas => _areas.Count > 0;

	public void ClearAreas()
	{
		_areas.Clear();
		InvalidateVisual();
		Changed?.Invoke();
	}

	/// <summary>Where the picture sits in the control, fitted and centred.</summary>
	Rect PictureRect()
	{
		if ( _bitmap is null )
			return default;
		var size = _bitmap.Size;
		var scale = Math.Min( Bounds.Width / size.Width, Bounds.Height / size.Height );
		var w = size.Width * scale;
		var h = size.Height * scale;
		return new Rect( (Bounds.Width - w) / 2, (Bounds.Height - h) / 2, w, h );
	}

	Point ToPicture( Point p )
	{
		var r = PictureRect();
		var s = _bitmap.Size.Width / r.Width;
		return new Point( Math.Clamp( (p.X - r.X) * s, 0, _bitmap.Size.Width ), Math.Clamp( (p.Y - r.Y) * s, 0, _bitmap.Size.Height ) );
	}

	Rect ToScreen( Rect picture )
	{
		var r = PictureRect();
		var s = r.Width / _bitmap.Size.Width;
		return new Rect( r.X + picture.X * s, r.Y + picture.Y * s, picture.Width * s, picture.Height * s );
	}

	Rect FrameBox()
	{
		var b = Pictures.AspectBox( (int)_bitmap.Size.Width, (int)_bitmap.Size.Height, Pictures.CardArtAspect, FocusX, FocusY, Zoom );
		return new Rect( b.X, b.Y, b.Width, b.Height );
	}

	public override void Render( DrawingContext context )
	{
		context.FillRectangle( new SolidColorBrush( Color.FromRgb( 18, 16, 24 ) ), new Rect( Bounds.Size ) );
		if ( _bitmap is null )
			return;
		var r = PictureRect();
		context.DrawImage( _bitmap, new Rect( _bitmap.Size ), r );

		if ( _mode == PictureMode.CardFrame )
		{
			var f = ToScreen( FrameBox() );
			var shade = new SolidColorBrush( Color.FromArgb( 160, 0, 0, 0 ) );
			context.FillRectangle( shade, new Rect( r.X, r.Y, r.Width, f.Y - r.Y ) );
			context.FillRectangle( shade, new Rect( r.X, f.Bottom, r.Width, r.Bottom - f.Bottom ) );
			context.FillRectangle( shade, new Rect( r.X, f.Y, f.X - r.X, f.Height ) );
			context.FillRectangle( shade, new Rect( f.Right, f.Y, r.Right - f.Right, f.Height ) );
			context.DrawRectangle( new Pen( new SolidColorBrush( Color.FromRgb( 226, 190, 110 ) ), 2 ), f );
		}

		var areaPen = new Pen( new SolidColorBrush( Color.FromRgb( 255, 214, 64 ) ), 2, new DashStyle( new double[] { 4, 3 }, 0 ) );
		var areaFill = new SolidColorBrush( Color.FromArgb( 60, 255, 214, 64 ) );
		foreach ( var a in _areas )
			context.DrawRectangle( areaFill, areaPen, ToScreen( a ) );
		if ( _dragBox is Rect d )
			context.DrawRectangle( areaFill, areaPen, ToScreen( d ) );
	}

	protected override void OnPointerPressed( PointerPressedEventArgs e )
	{
		base.OnPointerPressed( e );
		if ( _bitmap is null )
			return;
		var point = e.GetCurrentPoint( this );
		if ( _mode == PictureMode.MarkArea && point.Properties.IsRightButtonPressed )
		{
			ClearAreas();
			return;
		}
		if ( !point.Properties.IsLeftButtonPressed || _mode == PictureMode.Look )
			return;
		_dragStart = ToPicture( point.Position );
		e.Pointer.Capture( this );
		if ( _mode == PictureMode.CardFrame )
			MoveFrame( _dragStart.Value );
	}

	protected override void OnPointerMoved( PointerEventArgs e )
	{
		base.OnPointerMoved( e );
		if ( _dragStart is not Point start || _bitmap is null )
			return;
		var now = ToPicture( e.GetPosition( this ) );
		if ( _mode == PictureMode.MarkArea )
		{
			_dragBox = new Rect( start, now ).Normalize();
			InvalidateVisual();
		}
		else if ( _mode == PictureMode.CardFrame )
			MoveFrame( now );
	}

	protected override void OnPointerReleased( PointerReleasedEventArgs e )
	{
		base.OnPointerReleased( e );
		if ( _dragBox is Rect d && d.Width >= 6 && d.Height >= 6 )
		{
			_areas.Add( d );
			Changed?.Invoke();
		}
		_dragStart = null;
		_dragBox = null;
		e.Pointer.Capture( null );
		InvalidateVisual();
	}

	protected override void OnPointerWheelChanged( PointerWheelEventArgs e )
	{
		base.OnPointerWheelChanged( e );
		if ( _mode != PictureMode.CardFrame || _bitmap is null )
			return;
		Zoom = Math.Clamp( Zoom * (e.Delta.Y > 0 ? 1.1 : 1 / 1.1), 1.0, 4.0 );
		e.Handled = true;
		InvalidateVisual();
		Changed?.Invoke();
	}

	void MoveFrame( Point picture )
	{
		// Keep the focus where the frame can actually sit, so dragging back from an edge moves it at once.
		var box = FrameBox();
		var halfX = box.Width / 2 / _bitmap.Size.Width;
		var halfY = box.Height / 2 / _bitmap.Size.Height;
		FocusX = Math.Clamp( picture.X / _bitmap.Size.Width, halfX, 1 - halfX );
		FocusY = Math.Clamp( picture.Y / _bitmap.Size.Height, halfY, 1 - halfY );
		InvalidateVisual();
		Changed?.Invoke();
	}
}
