// Copyright (c) 2026 Niduus. All rights reserved.
using SkiaSharp;

namespace CsArtMaker.Imaging;

/// <summary>
/// "Pop": a finishing grade that makes a picture catch the eye without changing what is in it: clarity (local
/// contrast that brings out texture and engraving), bloom (glows and lit edges bleed soft light) and vibrance
/// (dull colours get richer, already strong ones are left alone). Shapes, faces and designs are untouched.
/// </summary>
public static class Polish
{
	public static SKBitmap Apply( SKBitmap source, double amount )
	{
		amount = Math.Clamp( amount, 0, 1 );
		var w = source.Width;
		var h = source.Height;
		using var rgba = source.Copy( SKColorType.Rgba8888 );
		if ( amount <= 0 )
			return rgba.Copy();
		var scale = Math.Max( w, h ) / 1536f;
		using var soft = Blur( rgba, 10 * scale );
		var px = rgba.GetPixelSpan().ToArray();
		var sp = soft.GetPixelSpan();

		// Bloom source: only the bright parts, blurred wide.
		var bright = new byte[px.Length];
		for ( var i = 0; i < px.Length; i += 4 )
		{
			var l = (px[i] * 0.2126f + px[i + 1] * 0.7152f + px[i + 2] * 0.0722f) / 255f;
			var k = Math.Clamp( (l - 0.62f) / 0.38f, 0, 1 );
			bright[i] = (byte)(px[i] * k);
			bright[i + 1] = (byte)(px[i + 1] * k);
			bright[i + 2] = (byte)(px[i + 2] * k);
			bright[i + 3] = 255;
		}
		using var brightMap = new SKBitmap( new SKImageInfo( w, h, SKColorType.Rgba8888, SKAlphaType.Premul ) );
		WeaponStamp.Write( brightMap, bright );
		using var glow = Blur( brightMap, 18 * scale );
		var gp = glow.GetPixelSpan();

		var clarity = (float)(0.45 * amount);
		var bloom = (float)(0.45 * amount);
		var vibrance = (float)(0.35 * amount);
		var outp = new byte[px.Length];
		for ( var i = 0; i < px.Length; i += 4 )
		{
			var c = new float[3];
			for ( var ch = 0; ch < 3; ch++ )
			{
				var v = px[i + ch] / 255f;
				var s = sp[i + ch] / 255f;
				v += (v - s) * clarity * 1.6f;                       // clarity
				var g = gp[i + ch] / 255f * bloom;
				v = 1 - (1 - Math.Clamp( v, 0, 1 )) * (1 - g);      // bloom (screen)
				c[ch] = v;
			}
			// Vibrance: push saturation more where it is low.
			var mean = (c[0] + c[1] + c[2]) / 3;
			var max = Math.Max( c[0], Math.Max( c[1], c[2] ) );
			var min = Math.Min( c[0], Math.Min( c[1], c[2] ) );
			var sat = max - min;
			var boost = 1 + vibrance * (1 - sat);
			for ( var ch = 0; ch < 3; ch++ )
				outp[i + ch] = (byte)Math.Clamp( (mean + (c[ch] - mean) * boost) * 255f, 0, 255 );
			outp[i + 3] = px[i + 3];
		}
		var result = new SKBitmap( new SKImageInfo( w, h, SKColorType.Rgba8888, rgba.AlphaType ) );
		WeaponStamp.Write( result, outp );
		return result;
	}

	static SKBitmap Blur( SKBitmap source, float sigma )
	{
		var result = new SKBitmap( new SKImageInfo( source.Width, source.Height, SKColorType.Rgba8888, SKAlphaType.Premul ) );
		using var canvas = new SKCanvas( result );
		using var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur( sigma, sigma, SKShaderTileMode.Clamp ) };
		canvas.DrawBitmap( source, 0, 0, paint );
		return result;
	}
}
