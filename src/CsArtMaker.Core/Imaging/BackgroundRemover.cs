// Copyright (c) 2026 Niduus. All rights reserved.
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace CsArtMaker.Imaging;

/// <summary>
/// Cuts the subject out of a picture (transparent background) with ISNet (the model rembg uses), on the CPU.
/// The mask is computed at 1024 x 1024, scaled back, softened slightly and used as the alpha channel.
/// </summary>
public static class BackgroundRemover
{
	const int Size = 1024;

	public static SKBitmap Remove( SKBitmap source, string modelPath, float threshold = 0f )
	{
		using var options = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
		// Leave CPU for the rest of the PC.
		options.IntraOpNumThreads = Math.Max( 1, Environment.ProcessorCount - 2 );
		using var session = new InferenceSession( modelPath, options );

		using var rgba = source.Copy( SKColorType.Rgba8888 );
		using var small = Pictures.Resize( rgba, Size, Size );
		using var smallRgba = small.Copy( SKColorType.Rgba8888 );
		var px = smallRgba.GetPixelSpan();
		var input = new DenseTensor<float>( new[] { 1, 3, Size, Size } );
		// rembg's ISNet normalisation: x / 255, minus 0.5, divided by 1.
		for ( var y = 0; y < Size; y++ )
			for ( var x = 0; x < Size; x++ )
			{
				var i = (y * Size + x) * 4;
				input[0, 0, y, x] = px[i] / 255f - 0.5f;
				input[0, 1, y, x] = px[i + 1] / 255f - 0.5f;
				input[0, 2, y, x] = px[i + 2] / 255f - 0.5f;
			}
		var name = session.InputMetadata.Keys.First();
		using var results = session.Run( new[] { NamedOnnxValue.CreateFromTensor( name, input ) } );
		var output = results.First().AsTensor<float>();
		var min = float.MaxValue;
		var max = float.MinValue;
		foreach ( var v in output )
		{
			min = Math.Min( min, v );
			max = Math.Max( max, v );
		}
		var span = Math.Max( 1e-6f, max - min );

		using var mask = new SKBitmap( Size, Size, SKColorType.Gray8, SKAlphaType.Opaque );
		var m = new byte[Size * Size];
		for ( var y = 0; y < Size; y++ )
			for ( var x = 0; x < Size; x++ )
			{
				var a = (output[0, 0, y, x] - min) / span;
				if ( threshold > 0 )
					a = Math.Clamp( (a - threshold) / (1 - threshold), 0, 1 );
				m[y * Size + x] = (byte)(a * 255 + 0.5f);
			}
		System.Runtime.InteropServices.Marshal.Copy( m, 0, mask.GetPixels(), m.Length );

		// Scale the mask back with smooth filtering and use it as alpha.
		using var big = new SKBitmap( source.Width, source.Height, SKColorType.Gray8, SKAlphaType.Opaque );
		using ( var canvas = new SKCanvas( big ) )
		using ( var image = SKImage.FromBitmap( mask ) )
		using ( var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true } )
			canvas.DrawImage( image, new SKRect( 0, 0, source.Width, source.Height ), paint );
		var alpha = big.GetPixelSpan();
		var result = new SKBitmap( source.Width, source.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul );
		var src = rgba.GetPixelSpan();
		var dst = new byte[source.Width * source.Height * 4];
		var rowBytes = big.RowBytes;
		for ( var y = 0; y < source.Height; y++ )
			for ( var x = 0; x < source.Width; x++ )
			{
				var i = (y * source.Width + x) * 4;
				var a = alpha[y * rowBytes + x];
				dst[i] = src[i];
				dst[i + 1] = src[i + 1];
				dst[i + 2] = src[i + 2];
				dst[i + 3] = a;
			}
		System.Runtime.InteropServices.Marshal.Copy( dst, 0, result.GetPixels(), dst.Length );
		return result;
	}
}
