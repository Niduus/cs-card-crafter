// Copyright (c) 2026 Niduus. All rights reserved.
using SkiaSharp;

namespace CsArtMaker.Imaging;

/// <summary>
/// Cuts a big picture into overlapping tiles the engine can repaint within 8 GB, and blends the repainted tiles
/// back with soft seams (each tile fades out across the overlap, so no hard edges show).
/// </summary>
public static class Tiles
{
	/// <summary>Start positions along one side; every tile is the same size and they cover the whole side.</summary>
	public static List<int> Positions( int length, int tile, int overlap )
	{
		if ( length <= tile )
			return new List<int> { 0 };
		var count = Count( length, tile, overlap );
		var span = length - tile;
		// Evenly spread, on the 8 px grid, last tile flush with the edge.
		return Enumerable.Range( 0, count ).Select( i => i == count - 1 ? span : (int)Math.Round( span * (double)i / (count - 1) / 8 ) * 8 ).Distinct().ToList();
	}

	public static int Count( int length, int tile, int overlap )
	{
		if ( length <= tile )
			return 1;
		return (int)Math.Ceiling( (double)(length - overlap) / (tile - overlap) );
	}

	/// <summary>The engine's size step: SD 1.5 latents must divide by 8, so tiles are multiples of 64 px.</summary>
	public const int Step = 64;

	/// <summary>A tile side that fits inside the picture side and is a multiple of 64 px (the engine refuses anything else).</summary>
	public static int Side( int length, int tile ) => Math.Max( Step, Math.Min( tile / Step * Step, length / Step * Step ) );

	/// <summary>The tile boxes for a picture, row by row. Every tile is the same size, a multiple of 64 px.</summary>
	public static List<Box> Boxes( int width, int height, int tile, int overlap )
	{
		var tw = Side( width, tile );
		var th = Side( height, tile );
		var boxes = new List<Box>();
		foreach ( var y in Positions( height, th, overlap ) )
			foreach ( var x in Positions( width, tw, overlap ) )
				boxes.Add( new Box( x, y, tw, th ) );
		return boxes;
	}

	/// <summary>Blends repainted tiles over the picture. Each tile's weight ramps up from its inner edges.</summary>
	public static SKBitmap Blend( SKBitmap picture, IReadOnlyList<Box> boxes, IReadOnlyList<SKBitmap> painted, int overlap )
	{
		var w = picture.Width;
		var h = picture.Height;
		var sum = new float[w * h * 3];
		var weight = new float[w * h];
		var ramp = Math.Max( 8, overlap );
		for ( var t = 0; t < boxes.Count; t++ )
		{
			var b = boxes[t];
			using var sized = painted[t].Width == b.Width && painted[t].Height == b.Height ? null : Pictures.Resize( painted[t], b.Width, b.Height );
			using var tile = (sized ?? painted[t]).Copy( SKColorType.Rgba8888 );
			var px = tile.GetPixelSpan();
			for ( var y = 0; y < b.Height; y++ )
			{
				var gy = b.Y + y;
				if ( gy >= h )
					break;
				// Edges on the picture's border keep full weight; inner edges fade across the overlap.
				var wy = Fade( y, b.Height, ramp, b.Y == 0, b.Y + b.Height >= h );
				for ( var x = 0; x < b.Width; x++ )
				{
					var gx = b.X + x;
					if ( gx >= w )
						break;
					var wt = wy * Fade( x, b.Width, ramp, b.X == 0, b.X + b.Width >= w );
					if ( wt <= 0 )
						continue;
					var i = (y * b.Width + x) * 4;
					var g = gy * w + gx;
					sum[g * 3] += px[i] * wt;
					sum[g * 3 + 1] += px[i + 1] * wt;
					sum[g * 3 + 2] += px[i + 2] * wt;
					weight[g] += wt;
				}
			}
		}

		var result = picture.Copy( SKColorType.Rgba8888 );
		var output = result.GetPixelSpan().ToArray();
		for ( var g = 0; g < w * h; g++ )
		{
			if ( weight[g] <= 0 )
				continue;
			output[g * 4] = (byte)Math.Clamp( sum[g * 3] / weight[g] + 0.5f, 0, 255 );
			output[g * 4 + 1] = (byte)Math.Clamp( sum[g * 3 + 1] / weight[g] + 0.5f, 0, 255 );
			output[g * 4 + 2] = (byte)Math.Clamp( sum[g * 3 + 2] / weight[g] + 0.5f, 0, 255 );
			output[g * 4 + 3] = 255;
		}
		System.Runtime.InteropServices.Marshal.Copy( output, 0, result.GetPixels(), output.Length );
		return result;
	}

	static float Fade( int i, int size, int ramp, bool startIsBorder, bool endIsBorder )
	{
		var a = startIsBorder ? 1f : Math.Min( 1f, (i + 1f) / ramp );
		var b = endIsBorder ? 1f : Math.Min( 1f, (size - i) / (float)ramp );
		return Math.Min( a, b );
	}
}
