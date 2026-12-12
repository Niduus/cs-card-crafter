// Copyright (c) 2026 Niduus. All rights reserved.
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace CsArtMaker.Imaging;

/// <summary>
/// A face found in a picture: its box in picture pixels, how sure the finder is (0..1) and five landmarks
/// (eye on the picture's left, eye on the right, nose tip, mouth corner left, mouth corner right).
/// </summary>
public readonly record struct FoundFace( Box Box, float Score, SKPoint[] Points = null )
{
	/// <summary>Distance between the eyes in pixels.</summary>
	public float EyeDistance => Points is null ? 0 : SKPoint.Distance( Points[0], Points[1] );

	/// <summary>How far the nose sits off the eye line's middle, in eye distances: ~0 facing forward, larger when turned.</summary>
	public float Turn => Points is null || EyeDistance <= 0 ? 0 : (Points[2].X - (Points[0].X + Points[1].X) / 2) / EyeDistance;
}

/// <summary>
/// Finds faces with RetinaFace (MobileNetV2, ONNX, CPU, well under a second). It finds painted faces too, so each
/// new picture's face can be repainted from the character's portrait reference.
/// </summary>
public static class FaceFinder
{
	static readonly int[] Steps = { 8, 16, 32 };
	static readonly int[][] MinSizes = { new[] { 16, 32 }, new[] { 64, 128 }, new[] { 256, 512 } };

	/// <summary>Faces in picture pixels, surest first, overlapping finds merged.</summary>
	public static List<FoundFace> Find( SKBitmap picture, string modelPath, float minScore = 0.8f, int longSide = 640 )
	{
		using var options = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
		options.IntraOpNumThreads = Math.Max( 1, Environment.ProcessorCount - 2 );
		using var session = new InferenceSession( modelPath, options );
		var scale = longSide / (double)Math.Max( picture.Width, picture.Height );
		var w = Math.Max( 64, (int)(picture.Width * scale) / 32 * 32 );
		var h = Math.Max( 64, (int)(picture.Height * scale) / 32 * 32 );
		using var sized = Pictures.Resize( picture, w, h );
		using var rgba = sized.Copy( SKColorType.Rgba8888 );
		var px = rgba.GetPixelSpan();
		var input = new DenseTensor<float>( new[] { 1, 3, h, w } );
		for ( var y = 0; y < h; y++ )
			for ( var x = 0; x < w; x++ )
			{
				var i = (y * w + x) * 4;
				// Trained on BGR with the mean taken away.
				input[0, 0, y, x] = px[i + 2] - 104f;
				input[0, 1, y, x] = px[i + 1] - 117f;
				input[0, 2, y, x] = px[i] - 123f;
			}
		var name = session.InputMetadata.Keys.First();
		using var results = session.Run( new[] { NamedOnnxValue.CreateFromTensor( name, input ) } );
		var loc = results.First( r => r.Name == "loc" ).AsTensor<float>();
		var conf = results.First( r => r.Name == "conf" ).AsTensor<float>();
		var marks = results.First( r => r.Name == "landmarks" ).AsTensor<float>();
		var priors = Priors( w, h );
		var found = new List<FoundFace>();
		for ( var k = 0; k < priors.Count; k++ )
		{
			var score = conf[0, k, 1];
			if ( score < minScore )
				continue;
			var p = priors[k];
			var cx = p[0] + loc[0, k, 0] * 0.1f * p[2];
			var cy = p[1] + loc[0, k, 1] * 0.1f * p[3];
			var bw = p[2] * MathF.Exp( loc[0, k, 2] * 0.2f );
			var bh = p[3] * MathF.Exp( loc[0, k, 3] * 0.2f );
			var box = new Box( (int)((cx - bw / 2) * picture.Width ), (int)((cy - bh / 2) * picture.Height ), (int)(bw * picture.Width), (int)(bh * picture.Height) ).Clamp( picture.Width, picture.Height );
			var points = new SKPoint[5];
			for ( var m = 0; m < 5; m++ )
				points[m] = new SKPoint( (p[0] + marks[0, k, m * 2] * 0.1f * p[2]) * picture.Width, (p[1] + marks[0, k, m * 2 + 1] * 0.1f * p[3]) * picture.Height );
			if ( box.Width > 4 && box.Height > 4 )
				found.Add( new FoundFace( box, score, points ) );
		}
		return Merge( found );
	}

	/// <summary>RetinaFace anchor boxes (centre x, centre y, width, height, all 0..1) for a w x h input.</summary>
	public static List<float[]> Priors( int w, int h )
	{
		var list = new List<float[]>();
		for ( var s = 0; s < Steps.Length; s++ )
		{
			var step = Steps[s];
			for ( var i = 0; i < (int)Math.Ceiling( h / (double)step ); i++ )
				for ( var j = 0; j < (int)Math.Ceiling( w / (double)step ); j++ )
					foreach ( var m in MinSizes[s] )
						list.Add( new[] { (j + 0.5f) * step / w, (i + 0.5f) * step / h, m / (float)w, m / (float)h } );
		}
		return list;
	}

	/// <summary>Keeps the surest of each group of overlapping finds.</summary>
	public static List<FoundFace> Merge( List<FoundFace> found, double overlap = 0.4 )
	{
		var kept = new List<FoundFace>();
		foreach ( var f in found.OrderByDescending( f => f.Score ) )
			if ( kept.All( k => Iou( k.Box, f.Box ) < overlap ) )
				kept.Add( f );
		return kept;
	}

	static double Iou( Box a, Box b )
	{
		var x1 = Math.Max( a.X, b.X );
		var y1 = Math.Max( a.Y, b.Y );
		var x2 = Math.Min( a.X + a.Width, b.X + b.Width );
		var y2 = Math.Min( a.Y + a.Height, b.Y + b.Height );
		var inter = Math.Max( 0, x2 - x1 ) * (double)Math.Max( 0, y2 - y1 );
		var union = a.Width * (double)a.Height + b.Width * (double)b.Height - inter;
		return union <= 0 ? 0 : inter / union;
	}
}
