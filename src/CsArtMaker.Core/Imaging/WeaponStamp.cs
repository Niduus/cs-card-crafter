// Copyright (c) 2026 Niduus. All rights reserved.
using SkiaSharp;

namespace CsArtMaker.Imaging;

/// <summary>
/// Puts a character's real weapon into a picture, pixel for pixel: the weapon is cut out of its reference picture,
/// turned and scaled so its hilt and tip land on two points, and drawn in. Nothing about its design is repainted;
/// only a thin seam around it is blended afterwards (and an optional gentle colour match to the scene's light).
/// </summary>
public static class WeaponStamp
{
	/// <summary>The weapon's long axis in a cut-out: the hilt end and the tip end (the narrower end is the tip).</summary>
	public static (SKPoint Hilt, SKPoint Tip) Axis( SKBitmap cutout )
	{
		using var rgba = cutout.Copy( SKColorType.Rgba8888 );
		var px = rgba.GetPixelSpan();
		var w = rgba.Width;
		var h = rgba.Height;
		double n = 0, sx = 0, sy = 0;
		for ( var y = 0; y < h; y++ )
			for ( var x = 0; x < w; x++ )
				if ( px[(y * w + x) * 4 + 3] > 127 ) { n++; sx += x; sy += y; }
		if ( n < 10 )
			throw new InvalidOperationException( "The weapon picture has nothing left after cutting out its background." );
		var mx = sx / n;
		var my = sy / n;
		double cxx = 0, cyy = 0, cxy = 0;
		for ( var y = 0; y < h; y++ )
			for ( var x = 0; x < w; x++ )
				if ( px[(y * w + x) * 4 + 3] > 127 )
				{
					var dx = x - mx; var dy = y - my;
					cxx += dx * dx; cyy += dy * dy; cxy += dx * dy;
				}
		// Main axis of the covariance (the blade's length direction).
		var angle = 0.5 * Math.Atan2( 2 * cxy, cxx - cyy );
		var ux = Math.Cos( angle );
		var uy = Math.Sin( angle );
		double min = double.MaxValue, max = double.MinValue;
		for ( var y = 0; y < h; y++ )
			for ( var x = 0; x < w; x++ )
				if ( px[(y * w + x) * 4 + 3] > 127 )
				{
					var t = (x - mx) * ux + (y - my) * uy;
					min = Math.Min( min, t ); max = Math.Max( max, t );
				}
		// Width near each end: the tip end is narrower than the hilt end (crossguard, pommel).
		var len = max - min;
		double wideMin = 0, wideMax = 0;
		for ( var y = 0; y < h; y++ )
			for ( var x = 0; x < w; x++ )
				if ( px[(y * w + x) * 4 + 3] > 127 )
				{
					var t = (x - mx) * ux + (y - my) * uy;
					var side = Math.Abs( -(x - mx) * uy + (y - my) * ux );
					if ( t < min + len * 0.3 ) wideMin = Math.Max( wideMin, side );
					if ( t > max - len * 0.3 ) wideMax = Math.Max( wideMax, side );
				}
		var a = new SKPoint( (float)(mx + ux * min), (float)(my + uy * min) );
		var b = new SKPoint( (float)(mx + ux * max), (float)(my + uy * max) );
		return wideMin >= wideMax ? (a, b) : (b, a);
	}

	/// <summary>The transform that moves the reference's hilt/tip onto the picture's hilt/tip (turn + even scale).</summary>
	public static SKMatrix Fit( SKPoint refHilt, SKPoint refTip, SKPoint hilt, SKPoint tip )
	{
		var rv = refTip - refHilt;
		var pv = tip - hilt;
		var rl = Math.Max( 1e-3, rv.Length );
		var scale = (float)(pv.Length / rl);
		var turn = (float)((Math.Atan2( pv.Y, pv.X ) - Math.Atan2( rv.Y, rv.X )) * 180 / Math.PI);
		var m = SKMatrix.CreateTranslation( -refHilt.X, -refHilt.Y );
		m = m.PostConcat( SKMatrix.CreateScale( scale, scale ) );
		m = m.PostConcat( SKMatrix.CreateRotationDegrees( turn ) );
		return m.PostConcat( SKMatrix.CreateTranslation( hilt.X, hilt.Y ) );
	}

	/// <summary>
	/// Like <see cref="Fit(SKPoint, SKPoint, SKPoint, SKPoint)"/>, but seen at an angle: <paramref name="tipScale"/>
	/// below 1 makes the tip end narrower (pointing away), above 1 wider (pointing at the viewer). Straight lines stay
	/// straight; the weapon's design is only viewed in perspective, never redrawn.
	/// </summary>
	public static SKMatrix Fit( SKPoint refHilt, SKPoint refTip, SKPoint hilt, SKPoint tip, double tipScale )
	{
		if ( Math.Abs( tipScale - 1 ) < 0.01 )
			return Fit( refHilt, refTip, hilt, tip );
		var rv = refTip - refHilt;
		var rl = Math.Max( 1e-3f, rv.Length );
		var rn = new SKPoint( -rv.Y / rl, rv.X / rl );
		var pv = tip - hilt;
		var pl = Math.Max( 1e-3f, pv.Length );
		var pn = new SKPoint( -pv.Y / pl, pv.X / pl );
		var half = rl / 4;
		var scale = pl / rl;
		var ts = (float)Math.Clamp( tipScale, 0.3, 3 );
		SKPoint[] from =
		{
			refHilt + Mul( rn, half ), refHilt - Mul( rn, half ), refTip - Mul( rn, half ), refTip + Mul( rn, half ),
		};
		SKPoint[] to =
		{
			hilt + Mul( pn, half * scale ), hilt - Mul( pn, half * scale ), tip - Mul( pn, half * scale * ts ), tip + Mul( pn, half * scale * ts ),
		};
		return Homography( from, to );
	}

	static SKPoint Mul( SKPoint p, float k ) => new( p.X * k, p.Y * k );

	/// <summary>The perspective transform taking four points onto four points.</summary>
	public static SKMatrix Homography( SKPoint[] from, SKPoint[] to )
	{
		var a = new double[8, 9];
		for ( var i = 0; i < 4; i++ )
		{
			double x = from[i].X, y = from[i].Y, u = to[i].X, v = to[i].Y;
			double[] r1 = { x, y, 1, 0, 0, 0, -u * x, -u * y, u };
			double[] r2 = { 0, 0, 0, x, y, 1, -v * x, -v * y, v };
			for ( var j = 0; j < 9; j++ ) { a[i * 2, j] = r1[j]; a[i * 2 + 1, j] = r2[j]; }
		}
		// Gaussian elimination with partial pivoting.
		for ( var c = 0; c < 8; c++ )
		{
			var pivot = c;
			for ( var r = c + 1; r < 8; r++ )
				if ( Math.Abs( a[r, c] ) > Math.Abs( a[pivot, c] ) ) pivot = r;
			for ( var j = 0; j < 9; j++ ) (a[c, j], a[pivot, j]) = (a[pivot, j], a[c, j]);
			if ( Math.Abs( a[c, c] ) < 1e-12 )
				throw new InvalidOperationException( "Those weapon points can't be fitted." );
			for ( var r = 0; r < 8; r++ )
			{
				if ( r == c ) continue;
				var f = a[r, c] / a[c, c];
				for ( var j = c; j < 9; j++ ) a[r, j] -= f * a[c, j];
			}
		}
		var h = new double[8];
		for ( var i = 0; i < 8; i++ ) h[i] = a[i, 8] / a[i, i];
		return new SKMatrix( (float)h[0], (float)h[1], (float)h[2], (float)h[3], (float)h[4], (float)h[5], (float)h[6], (float)h[7], 1 );
	}

	/// <summary>
	/// A swing trail: fading copies of the weapon turned back around the hilt by up to <paramref name="degrees"/>
	/// (the way it came), drawn under the exact weapon so a slash reads as motion. 0 = none.
	/// </summary>
	public static void DrawTrail( SKCanvas canvas, SKBitmap cutout, SKMatrix fit, SKPoint hilt, double degrees, int copies = 10 )
	{
		if ( Math.Abs( degrees ) < 1 )
			return;
		using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.Medium, BlendMode = SKBlendMode.Plus };
		for ( var i = copies; i >= 1; i-- )
		{
			var t = i / (float)copies;
			var turn = SKMatrix.CreateRotationDegrees( (float)(-degrees * t), hilt.X, hilt.Y );
			var alpha = (byte)Math.Clamp( 70 * (1 - t) + 10, 0, 255 );
			paint.ColorFilter = SKColorFilter.CreateBlendMode( new SKColor( 255, 255, 255, alpha ), SKBlendMode.DstIn );
			paint.ImageFilter = SKImageFilter.CreateBlur( 2 + 6 * t, 2 + 6 * t );
			canvas.Save();
			canvas.SetMatrix( fit.PostConcat( turn ) );
			canvas.DrawBitmap( cutout, 0, 0, paint );
			canvas.Restore();
		}
	}

	/// <summary>
	/// Draws the weapon into a copy of the picture. <paramref name="match"/> 0..1 nudges its colours toward the light
	/// around it (0 = exactly the reference). <paramref name="keep"/> areas (hands over the grip) stay as they were.
	/// Returns the picture and the weapon's coverage mask (white = weapon) in picture pixels.
	/// </summary>
	public static (SKBitmap Picture, SKBitmap Mask) Place( SKBitmap picture, SKBitmap cutout, SKMatrix fit, double match = 0, IEnumerable<Box> keep = null,
		double swingDegrees = 0, SKPoint hilt = default )
	{
		var w = picture.Width;
		var h = picture.Height;
		using var trailed = picture.Copy( SKColorType.Rgba8888 );
		if ( Math.Abs( swingDegrees ) >= 1 )
		{
			using var canvas = new SKCanvas( trailed );
			DrawTrail( canvas, cutout, fit, hilt, swingDegrees );
		}
		picture = trailed;
		using var layer = new SKBitmap( new SKImageInfo( w, h, SKColorType.Rgba8888, SKAlphaType.Premul ) );
		using ( var canvas = new SKCanvas( layer ) )
		{
			canvas.Clear( SKColors.Transparent );
			canvas.SetMatrix( fit );
			using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
			canvas.DrawBitmap( cutout, 0, 0, paint );
		}
		var mask = new SKBitmap( new SKImageInfo( w, h, SKColorType.Gray8, SKAlphaType.Opaque ) );
		var result = picture.Copy( SKColorType.Rgba8888 );
		var lp = layer.GetPixelSpan();
		var mp = new byte[w * h];
		var rp = result.GetPixelSpan().ToArray();
		var tint = match > 0 ? Gain( result, layer, match ) : ((1f, 1f, 1f), false);
		var gain = tint.Item1;
		var ok = tint.Item2;
		var keepBoxes = (keep ?? Enumerable.Empty<Box>()).Select( k => k.Clamp( w, h ) ).ToList();
		for ( var y = 0; y < h; y++ )
			for ( var x = 0; x < w; x++ )
			{
				var i = y * w + x;
				var a = lp[i * 4 + 3];
				if ( a == 0 || keepBoxes.Any( k => x >= k.X && x < k.Right && y >= k.Y && y < k.Bottom ) )
				{
					mp[i] = 0;
					continue;
				}
				mp[i] = a;
				var af = a / 255f;
				for ( var c = 0; c < 3; c++ )
				{
					// Layer is premultiplied: colour = premul / alpha.
					var col = lp[i * 4 + c] / af;
					if ( ok ) col *= c == 0 ? gain.Item1 : c == 1 ? gain.Item2 : gain.Item3;
					var v = col * af + rp[i * 4 + c] * (1 - af);
					rp[i * 4 + c] = (byte)Math.Clamp( v, 0, 255 );
				}
			}
		Write( result, rp );
		Write( mask, mp );
		return (result, mask);
	}

	/// <summary>A thin band around the weapon's outline (white), for blending the seam without touching its design.</summary>
	public static SKBitmap Seam( SKBitmap mask, int outside = 6, int inside = 2 )
	{
		var w = mask.Width;
		var h = mask.Height;
		using var grown = Morph( mask, outside, true );
		using var shrunk = Morph( mask, inside, false );
		var seam = new SKBitmap( new SKImageInfo( w, h, SKColorType.Gray8, SKAlphaType.Opaque ) );
		var g = grown.GetPixelSpan();
		var s = shrunk.GetPixelSpan();
		var o = new byte[w * h];
		for ( var i = 0; i < o.Length; i++ )
			o[i] = (byte)(g[i] > 127 && s[i] <= 127 ? 255 : 0);
		Write( seam, o );
		return seam;
	}

	static SKBitmap Morph( SKBitmap mask, int radius, bool grow )
	{
		var w = mask.Width;
		var h = mask.Height;
		var src = mask.GetPixelSpan().ToArray();
		var tmp = new byte[src.Length];
		var dst = new byte[src.Length];
		// Separable square max/min filter.
		for ( var y = 0; y < h; y++ )
			for ( var x = 0; x < w; x++ )
			{
				var v = grow ? (byte)0 : (byte)255;
				for ( var d = -radius; d <= radius; d++ )
				{
					var xx = Math.Clamp( x + d, 0, w - 1 );
					var p = src[y * w + xx];
					v = grow ? Math.Max( v, p ) : Math.Min( v, p );
				}
				tmp[y * w + x] = v;
			}
		for ( var y = 0; y < h; y++ )
			for ( var x = 0; x < w; x++ )
			{
				var v = grow ? (byte)0 : (byte)255;
				for ( var d = -radius; d <= radius; d++ )
				{
					var yy = Math.Clamp( y + d, 0, h - 1 );
					var p = tmp[yy * w + x];
					v = grow ? Math.Max( v, p ) : Math.Min( v, p );
				}
				dst[y * w + x] = v;
			}
		var result = new SKBitmap( new SKImageInfo( w, h, SKColorType.Gray8, SKAlphaType.Opaque ) );
		Write( result, dst );
		return result;
	}

	/// <summary>Writes raw pixel bytes into a bitmap (rows are tightly packed for these sizes).</summary>
	public static void Write( SKBitmap bitmap, byte[] bytes ) =>
		System.Runtime.InteropServices.Marshal.Copy( bytes, 0, bitmap.GetPixels(), Math.Min( bytes.Length, bitmap.ByteCount ) );

	/// <summary>Per-channel gain that moves the weapon's average colour part way toward the scene's around it.</summary>
	static ((float R, float G, float B), bool) Gain( SKBitmap picture, SKBitmap layer, double match )
	{
		var w = picture.Width;
		var h = picture.Height;
		var lp = layer.GetPixelSpan();
		var pp = picture.GetPixelSpan();
		double[] weapon = new double[3], scene = new double[3];
		double wn = 0, sn = 0;
		var bounds = Bounds( lp, w, h );
		if ( bounds is null )
			return ((1, 1, 1), false);
		var b = bounds.Value;
		var pad = Math.Max( b.Width, b.Height ) / 6;
		var area = new Box( b.X - pad, b.Y - pad, b.Width + pad * 2, b.Height + pad * 2 ).Clamp( w, h );
		for ( var y = area.Y; y < area.Bottom; y++ )
			for ( var x = area.X; x < area.Right; x++ )
			{
				var i = y * w + x;
				var a = lp[i * 4 + 3];
				if ( a > 200 )
				{
					for ( var c = 0; c < 3; c++ ) weapon[c] += lp[i * 4 + c] * 255.0 / a;
					wn++;
				}
				else if ( a == 0 )
				{
					for ( var c = 0; c < 3; c++ ) scene[c] += pp[i * 4 + c];
					sn++;
				}
			}
		if ( wn < 10 || sn < 10 )
			return ((1, 1, 1), false);
		var g = new float[3];
		for ( var c = 0; c < 3; c++ )
		{
			var wm = Math.Max( 8, weapon[c] / wn );
			var sm = Math.Max( 8, scene[c] / sn );
			// Only the tint, not the brightness of the scene: normalise both to their own average first.
			var wl = (weapon[0] + weapon[1] + weapon[2]) / wn / 3;
			var sl = (scene[0] + scene[1] + scene[2]) / sn / 3;
			var target = (sm / Math.Max( 8, sl )) / (wm / Math.Max( 8, wl ));
			g[c] = (float)Math.Clamp( 1 + (target - 1) * Math.Clamp( match, 0, 1 ), 0.6, 1.6 );
		}
		return ((g[0], g[1], g[2]), true);
	}

	static Box? Bounds( ReadOnlySpan<byte> rgba, int w, int h )
	{
		int x0 = w, y0 = h, x1 = -1, y1 = -1;
		for ( var y = 0; y < h; y++ )
			for ( var x = 0; x < w; x++ )
				if ( rgba[(y * w + x) * 4 + 3] > 0 )
				{
					x0 = Math.Min( x0, x ); y0 = Math.Min( y0, y ); x1 = Math.Max( x1, x ); y1 = Math.Max( y1, y );
				}
		return x1 < 0 ? null : new Box( x0, y0, x1 - x0 + 1, y1 - y0 + 1 );
	}
}
