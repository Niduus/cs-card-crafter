// Copyright (c) 2026 Niduus. All rights reserved.
using SkiaSharp;

namespace CsArtMaker.Imaging;

/// <summary>
/// Puts a character's real face (from their card art) onto a new picture, 1:1: the reference face is lined up to
/// the new face by its eyes, nose and mouth (move, turn, scale), its colours are matched to the new picture's light,
/// and it is blended in with a soft oval edge. Painting alone can't reproduce an exact face; this keeps every
/// feature as drawn.
/// </summary>
public static class FaceStamp
{
	/// <summary>Largest difference in head turn (see <see cref="FoundFace.Turn"/>) a stamp is used for.</summary>
	public const float MaxTurnDifference = 0.22f;

	/// <summary>True when the two faces look the same way closely enough for the reference face to fit.</summary>
	public static bool Fits( FoundFace target, FoundFace reference ) =>
		target.Points is not null && reference.Points is not null && target.EyeDistance >= 12 && reference.EyeDistance >= 12
		&& Math.Abs( target.Turn - reference.Turn ) <= MaxTurnDifference;

	/// <summary>
	/// The move/turn/scale that takes the reference landmarks onto the target ones (least squares over all five).
	/// </summary>
	public static SKMatrix Align( SKPoint[] from, SKPoint[] to )
	{
		// Solve [x -y 1 0; y x 0 1] [a b tx ty]' = [u v]' by normal equations.
		var ata = new double[4, 4];
		var atb = new double[4];
		for ( var i = 0; i < from.Length; i++ )
		{
			var rows = new[] { (new double[] { from[i].X, -from[i].Y, 1, 0 }, (double)to[i].X), (new double[] { from[i].Y, from[i].X, 0, 1 }, (double)to[i].Y) };
			foreach ( var (r, v) in rows )
				for ( var j = 0; j < 4; j++ )
				{
					atb[j] += r[j] * v;
					for ( var k = 0; k < 4; k++ )
						ata[j, k] += r[j] * r[k];
				}
		}
		var x = Solve( ata, atb );
		return new SKMatrix( (float)x[0], (float)-x[1], (float)x[2], (float)x[1], (float)x[0], (float)x[3], 0, 0, 1 );
	}

	static double[] Solve( double[,] a, double[] b )
	{
		var n = b.Length;
		var m = new double[n, n + 1];
		for ( var i = 0; i < n; i++ )
		{
			for ( var j = 0; j < n; j++ )
				m[i, j] = a[i, j];
			m[i, n] = b[i];
		}
		for ( var c = 0; c < n; c++ )
		{
			var pivot = c;
			for ( var r = c + 1; r < n; r++ )
				if ( Math.Abs( m[r, c] ) > Math.Abs( m[pivot, c] ) )
					pivot = r;
			for ( var j = 0; j <= n; j++ )
				(m[c, j], m[pivot, j]) = (m[pivot, j], m[c, j]);
			for ( var r = 0; r < n; r++ )
			{
				if ( r == c || m[c, c] == 0 )
					continue;
				var f = m[r, c] / m[c, c];
				for ( var j = c; j <= n; j++ )
					m[r, j] -= f * m[c, j];
			}
		}
		var x = new double[n];
		for ( var i = 0; i < n; i++ )
			x[i] = m[i, i] == 0 ? 0 : m[i, n] / m[i, i];
		return x;
	}

	/// <summary>The soft oval the face is blended through: brows to chin, cheek to cheek, edge feathered.</summary>
	public static SKBitmap Mask( int width, int height, FoundFace face )
	{
		var p = face.Points;
		var eyes = new SKPoint( (p[0].X + p[1].X) / 2, (p[0].Y + p[1].Y) / 2 );
		var mouth = new SKPoint( (p[3].X + p[4].X) / 2, (p[3].Y + p[4].Y) / 2 );
		var d = face.EyeDistance;
		var down = SKPoint.Distance( eyes, mouth );
		var cx = (eyes.X + mouth.X) / 2;
		var cy = (eyes.Y + mouth.Y) / 2;
		var rx = d * 1.15f;
		var ry = down * 1.55f;
		var angle = (float)(Math.Atan2( p[1].Y - p[0].Y, p[1].X - p[0].X ) * 180 / Math.PI);
		var mask = new SKBitmap( new SKImageInfo( width, height, SKColorType.Gray8, SKAlphaType.Opaque ) );
		using var canvas = new SKCanvas( mask );
		canvas.Clear( SKColors.Black );
		using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true, MaskFilter = SKMaskFilter.CreateBlur( SKBlurStyle.Normal, Math.Max( 1, d * 0.18f ) ) };
		canvas.Save();
		canvas.RotateDegrees( angle, cx, cy );
		canvas.DrawOval( new SKRect( cx - rx, cy - ry * 0.95f, cx + rx, cy + ry ), paint );
		canvas.Restore();
		return mask;
	}

	/// <summary>
	/// Shades the stamped face like the painted scene: the stamp's colours and fine detail (every feature) stay, its
	/// broad light and shadow are replaced by the painted picture's (blurred over <paramref name="radius"/> pixels),
	/// and a little of the scene's coloured light is mixed in. Only pixels the stamp changed are touched.
	/// </summary>
	public static SKBitmap Relight( SKBitmap painted, SKBitmap stamped, float radius, float tint = 0.35f )
	{
		using var p = painted.Copy( SKColorType.Rgba8888 );
		using var s = stamped.Copy( SKColorType.Rgba8888 );
		using var pb = Blur( p, radius );
		using var sb = Blur( s, radius );
		var P = p.GetPixelSpan();
		var S = s.GetPixelSpan();
		var PB = pb.GetPixelSpan();
		var SB = sb.GetPixelSpan();
		var o = S.ToArray();
		// Where the stamp changed anything, softened so the edge of the change doesn't show.
		var changed = new SKBitmap( new SKImageInfo( p.Width, p.Height, SKColorType.Gray8, SKAlphaType.Opaque ) );
		var ch = new byte[p.Width * p.Height];
		for ( var i = 0; i < ch.Length; i++ )
			ch[i] = (byte)(Math.Abs( P[i * 4] - S[i * 4] ) + Math.Abs( P[i * 4 + 1] - S[i * 4 + 1] ) + Math.Abs( P[i * 4 + 2] - S[i * 4 + 2] ) > 1 ? 255 : 0);
		System.Runtime.InteropServices.Marshal.Copy( ch, 0, changed.GetPixels(), ch.Length );
		changed.NotifyPixelsChanged();
		using ( changed )
		using ( var soft = Blur( changed, 3 ) )
		{
			var M = soft.GetPixelSpan();
			for ( var i = 0; i < ch.Length; i++ )
			{
				var m = M[i] / 255f;
				if ( m <= 0 )
					continue;
				var lp = 0.299f * PB[i * 4] + 0.587f * PB[i * 4 + 1] + 0.114f * PB[i * 4 + 2];
				var ls = 0.299f * SB[i * 4] + 0.587f * SB[i * 4 + 1] + 0.114f * SB[i * 4 + 2];
				var ratio = Math.Clamp( (lp + 8) / (ls + 8), 0.45f, 1.8f );
				for ( var c = 0; c < 3; c++ )
				{
					var lit = S[i * 4 + c] * ratio + (PB[i * 4 + c] - SB[i * 4 + c] * ratio) * tint;
					o[i * 4 + c] = (byte)Math.Clamp( Math.Round( S[i * 4 + c] * (1 - m) + lit * m ), 0, 255 );
				}
			}
		}
		var result = s.Copy();
		System.Runtime.InteropServices.Marshal.Copy( o, 0, result.GetPixels(), o.Length );
		result.NotifyPixelsChanged();
		return result;
	}

	static SKBitmap Blur( SKBitmap source, float radius )
	{
		var result = new SKBitmap( source.Info );
		using var canvas = new SKCanvas( result );
		using var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur( radius, radius, SKShaderTileMode.Clamp ) };
		canvas.DrawBitmap( source, 0, 0, paint );
		return result;
	}

	/// <summary>
	/// The picture with the reference face put in. <paramref name="colourMatch"/> 0 keeps the reference colours,
	/// 1 matches them fully to the new picture's skin light (0.5 by default: her skin tone stays, the scene light
	/// comes through).
	/// </summary>
	public static SKBitmap Stamp( SKBitmap picture, FoundFace target, SKBitmap reference, FoundFace refFace, float colourMatch = 0.5f )
	{
		var matrix = Align( refFace.Points, target.Points );
		using var warped = new SKBitmap( new SKImageInfo( picture.Width, picture.Height, SKColorType.Rgba8888, SKAlphaType.Premul ) );
		using ( var canvas = new SKCanvas( warped ) )
		{
			canvas.Clear( SKColors.Transparent );
			canvas.SetMatrix( matrix );
			using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
			canvas.DrawBitmap( reference, 0, 0, paint );
		}
		using var mask = Mask( picture.Width, picture.Height, target );
		using var basePic = picture.Copy( SKColorType.Rgba8888 );
		var a = basePic.GetPixelSpan();
		var w = warped.GetPixelSpan();
		var m = mask.GetPixelSpan();
		// Colour statistics inside the oval (where the warped face exists).
		double[] sumT = new double[3], sumW = new double[3], sqT = new double[3], sqW = new double[3];
		long n = 0;
		for ( var i = 0; i < m.Length; i++ )
		{
			if ( m[i] < 128 || w[i * 4 + 3] < 250 )
				continue;
			n++;
			for ( var c = 0; c < 3; c++ )
			{
				double tv = a[i * 4 + c], wv = w[i * 4 + c];
				sumT[c] += tv; sqT[c] += tv * tv; sumW[c] += wv; sqW[c] += wv * wv;
			}
		}
		var gain = new double[3];
		var shift = new double[3];
		for ( var c = 0; c < 3; c++ )
		{
			if ( n == 0 ) { gain[c] = 1; continue; }
			double mt = sumT[c] / n, mw = sumW[c] / n;
			double st = Math.Sqrt( Math.Max( 1, sqT[c] / n - mt * mt ) ), sw = Math.Sqrt( Math.Max( 1, sqW[c] / n - mw * mw ) );
			var targetStd = sw + (st - sw) * colourMatch;
			var targetMean = mw + (mt - mw) * colourMatch;
			gain[c] = targetStd / sw;
			shift[c] = targetMean - mw * gain[c];
		}
		var result = basePic.Copy();
		var o = result.GetPixelSpan().ToArray();
		for ( var i = 0; i < m.Length; i++ )
		{
			var alpha = m[i] / 255.0 * (w[i * 4 + 3] / 255.0);
			if ( alpha <= 0 )
				continue;
			for ( var c = 0; c < 3; c++ )
			{
				var face = Math.Clamp( w[i * 4 + c] * gain[c] + shift[c], 0, 255 );
				o[i * 4 + c] = (byte)Math.Round( a[i * 4 + c] * (1 - alpha) + face * alpha );
			}
		}
		System.Runtime.InteropServices.Marshal.Copy( o, 0, result.GetPixels(), o.Length );
		result.NotifyPixelsChanged();
		return result;
	}
}
