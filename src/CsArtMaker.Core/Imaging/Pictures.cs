// Copyright (c) 2026 Niduus. All rights reserved.
using SkiaSharp;

namespace CsArtMaker.Imaging;

/// <summary>A rectangle in image pixels.</summary>
public readonly record struct Box( int X, int Y, int Width, int Height )
{
	public int Right => X + Width;
	public int Bottom => Y + Height;
	public SKRectI ToSk() => new( X, Y, X + Width, Y + Height );
	public Box Clamp( int width, int height )
	{
		var x = Math.Clamp( X, 0, width - 1 );
		var y = Math.Clamp( Y, 0, height - 1 );
		return new Box( x, y, Math.Clamp( Width, 1, width - x ), Math.Clamp( Height, 1, height - y ) );
	}
	public override string ToString() => $"{X},{Y} {Width}x{Height}";
}

/// <summary>Picture helpers: load, save, crop, resize, masks and blending. Plain SkiaSharp, no window needed.</summary>
public static class Pictures
{
	/// <summary>The card art window on the game's card face: 88.98% x 44.07% of a 254 x 354 card (226 x 156).</summary>
	public const double CardArtAspect = (0.8898 * 254) / (0.4407 * 354);

	/// <summary>Sizes the engine paints at for each shape (SD 1.5 likes about 512 x 512 worth of pixels).</summary>
	public static (int Width, int Height) SizeFor( string shape ) => (shape ?? "card").ToLowerInvariant() switch
	{
		"square" => (576, 576),
		"portrait" => (512, 704),
		"wide" => (768, 432),
		_ => (704, 488),
	};

	public static SKBitmap Load( string path )
	{
		using var data = SKData.Create( path ) ?? throw new FileNotFoundException( "Picture not found", path );
		using var codec = SKCodec.Create( data ) ?? throw new InvalidDataException( "Not a picture: " + path );
		var bitmap = SKBitmap.Decode( codec, new SKImageInfo( codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul ) );
		return bitmap ?? throw new InvalidDataException( "Not a picture: " + path );
	}

	public static void SavePng( SKBitmap bitmap, string path )
	{
		Directory.CreateDirectory( Path.GetDirectoryName( Path.GetFullPath( path ) )! );
		using var image = SKImage.FromBitmap( bitmap );
		using var data = image.Encode( SKEncodedImageFormat.Png, 100 );
		using var file = File.Create( path );
		data.SaveTo( file );
	}

	public static byte[] EncodePng( SKBitmap bitmap )
	{
		using var image = SKImage.FromBitmap( bitmap );
		using var data = image.Encode( SKEncodedImageFormat.Png, 100 );
		return data.ToArray();
	}

	public static byte[] EncodeJpeg( SKBitmap bitmap, int quality = 88 )
	{
		using var image = SKImage.FromBitmap( bitmap );
		using var data = image.Encode( SKEncodedImageFormat.Jpeg, quality );
		return data.ToArray();
	}

	public static SKBitmap Resize( SKBitmap source, int width, int height )
	{
		var target = new SKBitmap( new SKImageInfo( width, height, SKColorType.Rgba8888, SKAlphaType.Premul ) );
		using var canvas = new SKCanvas( target );
		using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
		canvas.DrawBitmap( source, new SKRect( 0, 0, width, height ), paint );
		return target;
	}

	/// <summary>Shrinks a picture to fit inside max x max (never enlarges).</summary>
	public static SKBitmap Fit( SKBitmap source, int max )
	{
		var scale = Math.Min( 1.0, (double)max / Math.Max( source.Width, source.Height ) );
		return scale >= 1.0 ? source.Copy() : Resize( source, Math.Max( 1, (int)(source.Width * scale) ), Math.Max( 1, (int)(source.Height * scale) ) );
	}

	public static SKBitmap Crop( SKBitmap source, Box box )
	{
		box = box.Clamp( source.Width, source.Height );
		var target = new SKBitmap( new SKImageInfo( box.Width, box.Height, SKColorType.Rgba8888, SKAlphaType.Premul ) );
		using var canvas = new SKCanvas( target );
		canvas.DrawBitmap( source, box.ToSk(), new SKRect( 0, 0, box.Width, box.Height ) );
		return target;
	}

	/// <summary>
	/// The largest box of the given aspect that fits the picture, centred on (focusX, focusY) (0..1),
	/// shrunk by zoom (1 = as big as fits, 2 = half the size).
	/// </summary>
	public static Box AspectBox( int width, int height, double aspect, double focusX = 0.5, double focusY = 0.5, double zoom = 1.0 )
	{
		double w = width, h = width / aspect;
		if ( h > height )
		{
			h = height;
			w = height * aspect;
		}
		zoom = Math.Max( 1.0, zoom );
		w /= zoom;
		h /= zoom;
		var x = Math.Clamp( focusX * width - w / 2, 0, width - w );
		var y = Math.Clamp( focusY * height - h / 2, 0, height - h );
		return new Box( (int)Math.Round( x ), (int)Math.Round( y ), (int)Math.Round( w ), (int)Math.Round( h ) );
	}

	/// <summary>
	/// Keeps the original everywhere outside the mask (white = changed area), with a soft edge, so repainting one
	/// area never blurs the rest of the picture.
	/// </summary>
	public static SKBitmap KeepOutsideMask( SKBitmap original, SKBitmap repainted, SKBitmap mask, float feather = 6 )
	{
		var w = original.Width;
		var h = original.Height;
		using var fresh = repainted.Width == w && repainted.Height == h ? repainted.Copy() : Resize( repainted, w, h );
		using var softMask = SoftMask( mask, w, h, feather );
		var result = original.Copy();
		for ( var y = 0; y < h; y++ )
		{
			for ( var x = 0; x < w; x++ )
			{
				var a = softMask.GetPixel( x, y ).Red / 255f;
				if ( a <= 0 )
					continue;
				var o = original.GetPixel( x, y );
				var n = fresh.GetPixel( x, y );
				result.SetPixel( x, y, new SKColor( Mix( o.Red, n.Red, a ), Mix( o.Green, n.Green, a ), Mix( o.Blue, n.Blue, a ), 255 ) );
			}
		}
		return result;
	}

	static byte Mix( byte a, byte b, float t ) => (byte)Math.Clamp( a + (b - a) * t, 0, 255 );

	/// <summary>The mask scaled to the size, greyscale, blurred by feather pixels.</summary>
	public static SKBitmap SoftMask( SKBitmap mask, int width, int height, float feather )
	{
		var target = new SKBitmap( new SKImageInfo( width, height, SKColorType.Rgba8888, SKAlphaType.Premul ) );
		using var canvas = new SKCanvas( target );
		canvas.Clear( SKColors.Black );
		using var paint = new SKPaint { FilterQuality = SKFilterQuality.High };
		if ( feather > 0 )
			paint.ImageFilter = SKImageFilter.CreateBlur( feather, feather );
		canvas.DrawBitmap( mask, new SKRect( 0, 0, width, height ), paint );
		return target;
	}

	/// <summary>The box around every white pixel of a mask (null when the mask is empty).</summary>
	public static Box? MaskBounds( SKBitmap mask )
	{
		int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
		for ( var y = 0; y < mask.Height; y++ )
		{
			for ( var x = 0; x < mask.Width; x++ )
			{
				if ( mask.GetPixel( x, y ).Red < 128 )
					continue;
				minX = Math.Min( minX, x );
				minY = Math.Min( minY, y );
				maxX = Math.Max( maxX, x );
				maxY = Math.Max( maxY, y );
			}
		}
		return maxX < 0 ? null : new Box( minX, minY, maxX - minX + 1, maxY - minY + 1 );
	}

	/// <summary>
	/// A copy with a labelled pixel grid drawn over it, so Claude (or anyone) can point at an area by its
	/// coordinates. Labels show real pixel positions of the original picture.
	/// </summary>
	public static SKBitmap WithGrid( SKBitmap source, int spacing, double scale )
	{
		var result = source.Copy();
		using var canvas = new SKCanvas( result );
		using var line = new SKPaint { Color = new SKColor( 255, 255, 0, 110 ), StrokeWidth = 1, IsAntialias = false };
		using var shadow = new SKPaint { Color = new SKColor( 0, 0, 0, 200 ), IsAntialias = true };
		using var font = new SKFont( SKTypeface.Default, 11 );
		using var label = new SKPaint { Color = SKColors.Yellow, IsAntialias = true };
		var step = spacing * scale;
		for ( double x = step, i = 1; x < result.Width; x += step, i++ )
		{
			canvas.DrawLine( (float)x, 0, (float)x, result.Height, line );
			Text( canvas, $"{(int)(i * spacing)}", (float)x + 2, 12, font, label, shadow );
		}
		for ( double y = step, i = 1; y < result.Height; y += step, i++ )
		{
			canvas.DrawLine( 0, (float)y, result.Width, (float)y, line );
			Text( canvas, $"{(int)(i * spacing)}", 2, (float)y - 2, font, label, shadow );
		}
		return result;
	}

	static void Text( SKCanvas canvas, string text, float x, float y, SKFont font, SKPaint paint, SKPaint shadow )
	{
		canvas.DrawText( text, x + 1, y + 1, font, shadow );
		canvas.DrawText( text, x, y, font, paint );
	}

	public static SKBitmap Blank( int width, int height, SKColor color )
	{
		var b = new SKBitmap( new SKImageInfo( width, height, SKColorType.Rgba8888, SKAlphaType.Premul ) );
		using var canvas = new SKCanvas( b );
		canvas.Clear( color );
		return b;
	}
}
