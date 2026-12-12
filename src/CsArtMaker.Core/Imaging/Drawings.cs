// Copyright (c) 2026 Niduus. All rights reserved.
using SkiaSharp;

namespace CsArtMaker.Imaging;

/// <summary>
/// A shape in picture pixels. rect: [x, y, w, h]; ellipse: [centreX, centreY, radiusX, radiusY];
/// polygon: [x1, y1, x2, y2, ...]; line: a stroke through the points, Width pixels wide.
/// </summary>
public sealed class Shape
{
	public string Kind { get; set; } = "rect";
	public List<double> Points { get; set; } = new();
	public double Width { get; set; } = 12;
	/// <summary>For masks: true paints black (keep) instead of white (change), to cut holes.</summary>
	public bool Erase { get; set; }
}

/// <summary>One figure for a pose guide: joint name to [x, y]. Missing joints are skipped.</summary>
public sealed class PoseFigure
{
	public Dictionary<string, double[]> Joints { get; set; } = new();
}

/// <summary>Draws masks, sketch guides and pose guides the engine understands.</summary>
public static class Drawings
{
	/// <summary>White on black: white = the area to repaint.</summary>
	public static SKBitmap Mask( int width, int height, IEnumerable<Shape> shapes, float grow = 0 )
	{
		var b = Pictures.Blank( width, height, SKColors.Black );
		using var canvas = new SKCanvas( b );
		foreach ( var shape in shapes )
			Draw( canvas, shape, shape.Erase ? SKColors.Black : SKColors.White, grow );
		return b;
	}

	/// <summary>White lines on black, the way the sketch (scribble) guide model was trained.</summary>
	public static SKBitmap Scribble( int width, int height, IEnumerable<Shape> shapes )
	{
		var b = Pictures.Blank( width, height, SKColors.Black );
		using var canvas = new SKCanvas( b );
		foreach ( var shape in shapes )
		{
			// Sketch shapes are outlines unless they are strokes.
			var outline = shape.Kind is "rect" or "ellipse" or "polygon";
			Draw( canvas, shape, SKColors.White, 0, outline ? (float)Math.Max( 3, shape.Width ) : 0 );
		}
		return b;
	}

	static void Draw( SKCanvas canvas, Shape shape, SKColor color, float grow, float outline = 0 )
	{
		using var paint = new SKPaint
		{
			Color = color,
			IsAntialias = true,
			Style = outline > 0 ? SKPaintStyle.Stroke : SKPaintStyle.Fill,
			StrokeWidth = outline,
			StrokeCap = SKStrokeCap.Round,
			StrokeJoin = SKStrokeJoin.Round,
		};
		var p = shape.Points.Select( v => (float)v ).ToArray();
		switch ( (shape.Kind ?? "").ToLowerInvariant() )
		{
			case "rect" when p.Length >= 4:
				canvas.DrawRect( p[0] - grow, p[1] - grow, p[2] + grow * 2, p[3] + grow * 2, paint );
				break;
			case "ellipse" when p.Length >= 4:
				canvas.DrawOval( p[0], p[1], p[2] + grow, p[3] + grow, paint );
				break;
			case "polygon" when p.Length >= 6:
			{
				using var path = new SKPath();
				path.MoveTo( p[0], p[1] );
				for ( var i = 2; i + 1 < p.Length; i += 2 )
					path.LineTo( p[i], p[i + 1] );
				path.Close();
				canvas.DrawPath( path, paint );
				if ( grow > 0 && outline == 0 )
				{
					using var edge = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = grow * 2, StrokeJoin = SKStrokeJoin.Round };
					canvas.DrawPath( path, edge );
				}
				break;
			}
			case "line" when p.Length >= 4:
			{
				using var path = new SKPath();
				path.MoveTo( p[0], p[1] );
				for ( var i = 2; i + 1 < p.Length; i += 2 )
					path.LineTo( p[i], p[i + 1] );
				paint.Style = SKPaintStyle.Stroke;
				paint.StrokeWidth = (float)shape.Width + grow * 2;
				canvas.DrawPath( path, paint );
				break;
			}
		}
	}

	/// <summary>OpenPose (COCO 18) joint order.</summary>
	public static readonly string[] JointNames =
	{
		"nose", "neck", "right_shoulder", "right_elbow", "right_wrist", "left_shoulder", "left_elbow", "left_wrist",
		"right_hip", "right_knee", "right_ankle", "left_hip", "left_knee", "left_ankle", "right_eye", "left_eye", "right_ear", "left_ear",
	};

	static readonly int[][] Limbs =
	{
		new[] { 1, 2 }, new[] { 1, 5 }, new[] { 2, 3 }, new[] { 3, 4 }, new[] { 5, 6 }, new[] { 6, 7 }, new[] { 1, 8 }, new[] { 8, 9 },
		new[] { 9, 10 }, new[] { 1, 11 }, new[] { 11, 12 }, new[] { 12, 13 }, new[] { 1, 0 }, new[] { 0, 14 }, new[] { 14, 16 },
		new[] { 0, 15 }, new[] { 15, 17 },
	};

	static readonly SKColor[] Colors =
	{
		new( 255, 0, 0 ), new( 255, 85, 0 ), new( 255, 170, 0 ), new( 255, 255, 0 ), new( 170, 255, 0 ), new( 85, 255, 0 ),
		new( 0, 255, 0 ), new( 0, 255, 85 ), new( 0, 255, 170 ), new( 0, 255, 255 ), new( 0, 170, 255 ), new( 0, 85, 255 ),
		new( 0, 0, 255 ), new( 85, 0, 255 ), new( 170, 0, 255 ), new( 255, 0, 255 ), new( 255, 0, 170 ), new( 255, 0, 85 ),
	};

	/// <summary>
	/// A standing figure filling one column of the picture (x0..x1), facing the viewer, feet near the bottom.
	/// Used to give each character of a group scene their own place, so they are painted as separate people.
	/// </summary>
	/// <summary>
	/// A standing figure seen from the front, back or side: two arms, two legs, whole body in frame. Seen from the
	/// back, left and right swap (the guide colours tell the model which side faces it) and the face points are
	/// left out; from the side, the body is narrow and one leg steps forward.
	/// </summary>
	public static PoseFigure Standing( double x0, double x1, double height, string facing )
	{
		var f = Standing( x0, x1, height );
		var cx = (x0 + x1) / 2;
		if ( facing == "back" )
		{
			var swapped = new Dictionary<string, double[]>();
			foreach ( var (name, xy) in f.Joints )
			{
				if ( name is "nose" or "right_eye" or "left_eye" )
					continue;
				var other = name.StartsWith( "left_" ) ? "right_" + name[5..] : name.StartsWith( "right_" ) ? "left_" + name[6..] : name;
				swapped[other] = xy;
			}
			f.Joints = swapped;
		}
		else if ( facing == "side" )
		{
			foreach ( var name in f.Joints.Keys.ToList() )
			{
				var xy = f.Joints[name];
				// Squash widths toward the centre line: a body seen side-on.
				f.Joints[name] = new[] { cx + (xy[0] - cx) * 0.25, xy[1] };
			}
			f.Joints.Remove( "left_eye" );
			f.Joints.Remove( "left_ear" );
			f.Joints["nose"] = new[] { cx + (x1 - x0) * 0.06, f.Joints["nose"][1] };
			// One leg a step forward, one back.
			var stride = (x1 - x0) * 0.07;
			// The forward leg's hip sits on the forward side, so the legs don't cross.
			f.Joints["right_hip"] = new[] { cx + stride * 0.15, f.Joints["right_hip"][1] };
			f.Joints["left_hip"] = new[] { cx - stride * 0.15, f.Joints["left_hip"][1] };
			f.Joints["right_knee"] = new[] { cx + stride * 0.6, f.Joints["right_knee"][1] };
			f.Joints["right_ankle"] = new[] { cx + stride, f.Joints["right_ankle"][1] };
			f.Joints["left_knee"] = new[] { cx - stride * 0.4, f.Joints["left_knee"][1] };
			f.Joints["left_ankle"] = new[] { cx - stride * 0.8, f.Joints["left_ankle"][1] };
		}
		return f;
	}

	public static PoseFigure Standing( double x0, double x1, double height )
	{
		var cx = (x0 + x1) / 2;
		var colW = x1 - x0;
		var top = height * 0.12;
		var tall = height * 0.82;
		double Y( double f ) => top + tall * f;
		var sh = Math.Min( colW * 0.22, tall * 0.11 );
		var hip = sh * 0.7;
		return new PoseFigure
		{
			Joints = new()
			{
				["nose"] = new[] { cx, Y( 0.06 ) },
				["right_eye"] = new[] { cx - sh * 0.15, Y( 0.045 ) },
				["left_eye"] = new[] { cx + sh * 0.15, Y( 0.045 ) },
				["right_ear"] = new[] { cx - sh * 0.3, Y( 0.055 ) },
				["left_ear"] = new[] { cx + sh * 0.3, Y( 0.055 ) },
				["neck"] = new[] { cx, Y( 0.15 ) },
				["right_shoulder"] = new[] { cx - sh, Y( 0.16 ) },
				["left_shoulder"] = new[] { cx + sh, Y( 0.16 ) },
				["right_elbow"] = new[] { cx - sh * 1.25, Y( 0.32 ) },
				["left_elbow"] = new[] { cx + sh * 1.25, Y( 0.32 ) },
				["right_wrist"] = new[] { cx - sh * 1.35, Y( 0.46 ) },
				["left_wrist"] = new[] { cx + sh * 1.35, Y( 0.46 ) },
				["right_hip"] = new[] { cx - hip, Y( 0.5 ) },
				["left_hip"] = new[] { cx + hip, Y( 0.5 ) },
				["right_knee"] = new[] { cx - hip * 1.05, Y( 0.73 ) },
				["left_knee"] = new[] { cx + hip * 1.05, Y( 0.73 ) },
				["right_ankle"] = new[] { cx - hip * 1.1, Y( 0.96 ) },
				["left_ankle"] = new[] { cx + hip * 1.1, Y( 0.96 ) },
			},
		};
	}

	/// <summary>The stick-figure picture the pose guide model was trained on (coloured limbs on black).</summary>
	public static SKBitmap Pose( int width, int height, IEnumerable<PoseFigure> figures )
	{
		var b = Pictures.Blank( width, height, SKColors.Black );
		using var canvas = new SKCanvas( b );
		var stick = Math.Max( 3f, Math.Min( width, height ) / 128f );
		foreach ( var figure in figures )
		{
			var points = JointNames.Select( n => figure.Joints.TryGetValue( n, out var xy ) && xy is { Length: >= 2 } ? (SKPoint?)new SKPoint( (float)xy[0], (float)xy[1] ) : null ).ToArray();
			for ( var i = 0; i < Limbs.Length; i++ )
			{
				var a = points[Limbs[i][0]];
				var c = points[Limbs[i][1]];
				if ( a is null || c is null )
					continue;
				var col = Colors[i];
				using var paint = new SKPaint { Color = new SKColor( (byte)(col.Red * 0.6), (byte)(col.Green * 0.6), (byte)(col.Blue * 0.6) ), StrokeWidth = stick * 2, StrokeCap = SKStrokeCap.Round, IsAntialias = true, Style = SKPaintStyle.Stroke };
				canvas.DrawLine( a.Value, c.Value, paint );
			}
			for ( var i = 0; i < points.Length; i++ )
			{
				if ( points[i] is not SKPoint pt )
					continue;
				using var dot = new SKPaint { Color = Colors[i], IsAntialias = true };
				canvas.DrawCircle( pt, stick, dot );
			}
		}
		return b;
	}
}
