// Copyright (c) 2026 Niduus. All rights reserved.
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace CsArtMaker.Imaging;

/// <summary>
/// Finds text anywhere in a picture (invented signatures, "branding", watermarks, letters) with the PP-OCRv4 text
/// detector (DBNet, ONNX, CPU, well under a second). Returns boxes around each word or line, a little enlarged so
/// a repaint covers the strokes completely. Card art never has text, so every box found is removed.
/// </summary>
public static class TextDetector
{
	static readonly float[] Mean = { 0.485f, 0.456f, 0.406f };
	static readonly float[] Std = { 0.229f, 0.224f, 0.225f };

	/// <summary>
	/// Text boxes in picture pixels. Big pictures are read in overlapping pieces at full size (a small signature
	/// shrunk to fit would be missed). Only line-shaped boxes count (wider than tall, not huge), so detailed
	/// armour or scales are never taken for text.
	/// </summary>
	public static List<Box> Find( SKBitmap picture, string modelPath, int piece = 1024, float threshold = 0.3f, float boxScore = 0.6f )
	{
		using var options = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
		options.IntraOpNumThreads = Math.Max( 1, Environment.ProcessorCount - 2 );
		using var session = new InferenceSession( modelPath, options );
		var found = new List<Box>();
		var boxes = picture.Width <= piece * 1.25 && picture.Height <= piece * 1.25
			? new List<Box> { new( 0, 0, picture.Width, picture.Height ) }
			: Tiles.Boxes( picture.Width, picture.Height, piece, 128 );
		foreach ( var b in boxes )
		{
			using var part = b.Width == picture.Width && b.Height == picture.Height ? picture.Copy() : Pictures.Crop( picture, b );
			foreach ( var t in Detect( session, part, threshold, boxScore ) )
				found.Add( new Box( t.X + b.X, t.Y + b.Y, t.Width, t.Height ) );
		}
		return found.Where( t => LineShaped( t, picture.Width, picture.Height ) ).ToList();
	}

	/// <summary>A word or line of writing: wider than tall, and small next to the picture.</summary>
	public static bool LineShaped( Box b, int width, int height ) =>
		b.Width >= b.Height * 1.4 && b.Width >= Math.Max( 40, width * 0.03 ) && b.Height <= Math.Max( 24, height * 0.09 ) && b.Width <= width * 0.6;

	static List<Box> Detect( InferenceSession session, SKBitmap picture, float threshold, float boxScore )
	{
		const int limit = 1280;
		var scale = Math.Min( 1.0, limit / (double)Math.Max( picture.Width, picture.Height ) );
		var w = Math.Max( 32, (int)Math.Round( picture.Width * scale / 32 ) * 32 );
		var h = Math.Max( 32, (int)Math.Round( picture.Height * scale / 32 ) * 32 );
		using var sized = Pictures.Resize( picture, w, h );
		using var rgba = sized.Copy( SKColorType.Rgba8888 );
		var px = rgba.GetPixelSpan();
		var input = new DenseTensor<float>( new[] { 1, 3, h, w } );
		for ( var y = 0; y < h; y++ )
			for ( var x = 0; x < w; x++ )
			{
				var i = (y * w + x) * 4;
				// PaddleOCR reads pictures as BGR.
				input[0, 0, y, x] = (px[i + 2] / 255f - Mean[0]) / Std[0];
				input[0, 1, y, x] = (px[i + 1] / 255f - Mean[1]) / Std[1];
				input[0, 2, y, x] = (px[i] / 255f - Mean[2]) / Std[2];
			}
		var name = session.InputMetadata.Keys.First();
		using var results = session.Run( new[] { NamedOnnxValue.CreateFromTensor( name, input ) } );
		var map = results.First().AsTensor<float>();
		var prob = new float[w * h];
		for ( var y = 0; y < h; y++ )
			for ( var x = 0; x < w; x++ )
				prob[y * w + x] = map[0, 0, y, x];
		var found = Boxes( prob, w, h, threshold, boxScore );
		var sx = picture.Width / (double)w;
		var sy = picture.Height / (double)h;
		return found.Select( b => new Box( (int)(b.X * sx), (int)(b.Y * sy), (int)Math.Ceiling( b.Width * sx ), (int)Math.Ceiling( b.Height * sy ) ).Clamp( picture.Width, picture.Height ) ).ToList();
	}

	/// <summary>Connected regions of the probability map above <paramref name="threshold"/>, scored and enlarged.</summary>
	public static List<Box> Boxes( float[] prob, int w, int h, float threshold, float boxScore )
	{
		var seen = new bool[prob.Length];
		var boxes = new List<Box>();
		var queue = new Queue<int>();
		for ( var start = 0; start < prob.Length; start++ )
		{
			if ( seen[start] || prob[start] < threshold )
				continue;
			int x0 = w, y0 = h, x1 = 0, y1 = 0, n = 0;
			double sum = 0;
			seen[start] = true;
			queue.Enqueue( start );
			while ( queue.Count > 0 )
			{
				var i = queue.Dequeue();
				int x = i % w, y = i / w;
				x0 = Math.Min( x0, x ); x1 = Math.Max( x1, x ); y0 = Math.Min( y0, y ); y1 = Math.Max( y1, y );
				n++; sum += prob[i];
				foreach ( var j in new[] { x > 0 ? i - 1 : -1, x < w - 1 ? i + 1 : -1, y > 0 ? i - w : -1, y < h - 1 ? i + w : -1 } )
					if ( j >= 0 && !seen[j] && prob[j] >= threshold )
					{
						seen[j] = true;
						queue.Enqueue( j );
					}
			}
			var bw = x1 - x0 + 1;
			var bh = y1 - y0 + 1;
			if ( n < 6 || Math.Min( bw, bh ) < 3 || sum / n < boxScore )
				continue;
			// DBNet shrinks text regions; grow them back (unclip ratio 1.6) plus a margin for the repaint.
			var grow = (int)Math.Ceiling( bw * bh * 1.6 / (2.0 * (bw + bh)) ) + 3;
			boxes.Add( new Box( x0 - grow, y0 - grow, bw + grow * 2, bh + grow * 2 ).Clamp( w, h ) );
		}
		return boxes;
	}

	/// <summary>Groups boxes that are close together (one repaint each group), largest side at most <paramref name="max"/>.</summary>
	public static List<Box> Groups( List<Box> boxes, int gap, int max )
	{
		var groups = boxes.ToList();
		bool merged;
		do
		{
			merged = false;
			for ( var i = 0; i < groups.Count && !merged; i++ )
				for ( var j = i + 1; j < groups.Count && !merged; j++ )
				{
					var a = groups[i]; var b = groups[j];
					var near = a.X - gap < b.Right && b.X - gap < a.Right && a.Y - gap < b.Bottom && b.Y - gap < a.Bottom;
					var x = Math.Min( a.X, b.X ); var y = Math.Min( a.Y, b.Y );
					var u = new Box( x, y, Math.Max( a.Right, b.Right ) - x, Math.Max( a.Bottom, b.Bottom ) - y );
					if ( near && Math.Max( u.Width, u.Height ) <= max )
					{
						groups[i] = u;
						groups.RemoveAt( j );
						merged = true;
					}
				}
		} while ( merged );
		return groups;
	}
}
