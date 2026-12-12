// Copyright (c) 2026 Niduus. All rights reserved.
using SkiaSharp;

namespace CsArtMaker.Video;

/// <summary>What a cut-in shows and how it moves.</summary>
public sealed class CutInSpec
{
	/// <summary>The character with a transparent background (a "cutout" picture).</summary>
	public SKBitmap Subject { get; set; }
	/// <summary>The scenery behind them (usually the original picture); null = a Mastery-coloured void.</summary>
	public SKBitmap Background { get; set; }
	/// <summary>
	/// When the scenery is the picture the character was cut from: that cut-out (same size), so the character's
	/// own shape is darkened out of the scenery instead of showing twice.
	/// </summary>
	public SKBitmap BackgroundHole { get; set; }
	public string Mastery { get; set; } = "";
	/// <summary>Big name text (e.g. the card name); empty = none.</summary>
	public string Title { get; set; } = "";
	/// <summary>Small line under the name (e.g. "Fusion Cast"); empty = none.</summary>
	public string Subtitle { get; set; } = "";
	public int Width { get; set; } = 1920;
	public int Height { get; set; } = 1080;
	public int Fps { get; set; } = 30;
	public double Seconds { get; set; } = 3.2;
	/// <summary>left or right: the side the character flies in from.</summary>
	public string From { get; set; } = "left";
	/// <summary>Where the character settles, 0 = left edge .. 1 = right edge.</summary>
	public double SubjectX { get; set; } = 0.38;
	/// <summary>Character height as a share of the frame height once landed.</summary>
	public double SubjectScale { get; set; } = 0.92;
	/// <summary>0 calm .. 1 strong (shake, flash, speed lines).</summary>
	public double Intensity { get; set; } = 0.8;
	/// <summary>No background, no letterbox: for overlaying in the game (WebM with alpha).</summary>
	public bool Transparent { get; set; }
	/// <summary>Typeface for the title; null = a bold serif.</summary>
	public SKTypeface Font { get; set; }
	public int Seed { get; set; } = 7;
}

/// <summary>Colours and particle kind per Mastery.</summary>
public sealed record CutInLook( SKColor Main, SKColor Glow, SKColor Dark, ParticleKind Particles );

public enum ParticleKind { Motes, Embers, Snow, Sparks, Leaves, Wisps, Smoke, Droplets, Runes }

/// <summary>
/// Renders a Master Duel-style "ace" cut-in from a still picture: the scene darkens, speed lines burst in the Mastery
/// colour, the character flies in with a motion trail, lands with a flash and a camera shake, a light sweep crosses
/// them, the name slams in, particles drift, then it fades. 2.5D: layers moved by a camera, no AI video, so a clip
/// renders in seconds on the CPU and the character stays exactly on-model.
/// </summary>
public sealed class CutInRenderer : IDisposable
{
	readonly CutInSpec _s;
	readonly CutInLook _look;
	readonly SKImage _subject;
	readonly SKImage _glow;
	readonly SKImage _background;
	readonly List<Particle> _particles = new();
	readonly SKTypeface _font;

	// Timeline (seconds).
	const double FlyIn = 0.42;
	const double TitleIn = 0.62;
	const double SweepStart = 0.95;
	const double SweepTime = 0.55;
	const double FadeTime = 0.35;

	public int FrameCount => (int)Math.Round( _s.Seconds * _s.Fps );

	/// <summary>Where the character settles; mirrored when they fly in from the right.</summary>
	double SubjectX => string.Equals( _s.From, "right", StringComparison.OrdinalIgnoreCase ) ? 1 - _s.SubjectX : _s.SubjectX;

	public CutInRenderer( CutInSpec spec )
	{
		_s = spec;
		_look = LookFor( spec.Mastery );
		_font = spec.Font ?? SKTypeface.FromFamilyName( "Georgia", SKFontStyle.Bold ) ?? SKTypeface.Default;
		var subject = Trim( spec.Subject ?? throw new ArgumentException( "A cut-in needs a character picture." ) );
		_subject = SKImage.FromBitmap( subject );
		_glow = MakeGlow( subject, _look.Glow );
		subject.Dispose();
		if ( spec.Background is not null && !spec.Transparent )
			_background = MakeBackground( spec.Background, spec.BackgroundHole, _look.Dark );
		var random = new Random( spec.Seed );
		var count = _look.Particles is ParticleKind.Smoke ? 26 : 90;
		for ( var i = 0; i < count; i++ )
			_particles.Add( Particle.Make( random, i % 3 == 0 ) );
	}

	public static CutInLook LookFor( string mastery ) => (mastery ?? "").Trim().ToLowerInvariant() switch
	{
		"ice" => new( new SKColor( 0x9F, 0xE7, 0xFF ), new SKColor( 0xC8, 0xF4, 0xFF ), new SKColor( 0x06, 0x1A, 0x2C ), ParticleKind.Snow ),
		"fire" => new( new SKColor( 0xFF, 0x7A, 0x1A ), new SKColor( 0xFF, 0xC0, 0x4A ), new SKColor( 0x2A, 0x06, 0x02 ), ParticleKind.Embers ),
		"storm" => new( new SKColor( 0x4F, 0xA8, 0xFF ), new SKColor( 0xC6, 0xE4, 0xFF ), new SKColor( 0x05, 0x0B, 0x22 ), ParticleKind.Sparks ),
		"myth" => new( new SKColor( 0xE8, 0xC2, 0x5A ), new SKColor( 0x5F, 0xE0, 0xD2 ), new SKColor( 0x08, 0x18, 0x1A ), ParticleKind.Runes ),
		"life" => new( new SKColor( 0x6E, 0xE0, 0x6A ), new SKColor( 0xD8, 0xFF, 0x9A ), new SKColor( 0x06, 0x1C, 0x08 ), ParticleKind.Leaves ),
		"death" => new( new SKColor( 0x9C, 0xE8, 0xA8 ), new SKColor( 0xC8, 0xFF, 0xD0 ), new SKColor( 0x04, 0x0C, 0x08 ), ParticleKind.Wisps ),
		"balance" => new( new SKColor( 0xF0, 0xF0, 0xF0 ), new SKColor( 0xE8, 0xC8, 0x6A ), new SKColor( 0x0C, 0x0C, 0x0C ), ParticleKind.Motes ),
		"shadow" => new( new SKColor( 0x9B, 0x5C, 0xFF ), new SKColor( 0xC9, 0xA6, 0xFF ), new SKColor( 0x0A, 0x02, 0x16 ), ParticleKind.Smoke ),
		"embraced" => new( new SKColor( 0xE0, 0x3C, 0xC8 ), new SKColor( 0x3C, 0xE0, 0xD0 ), new SKColor( 0x12, 0x02, 0x14 ), ParticleKind.Wisps ),
		"spectre" => new( new SKColor( 0x3C, 0xC8, 0xFF ), new SKColor( 0xB0, 0xF0, 0xFF ), new SKColor( 0x02, 0x0E, 0x1A ), ParticleKind.Wisps ),
		"crimson" => new( new SKColor( 0xD0, 0x10, 0x28 ), new SKColor( 0xFF, 0x5A, 0x6A ), new SKColor( 0x18, 0x00, 0x04 ), ParticleKind.Droplets ),
		"light" or "sun" => new( new SKColor( 0xFF, 0xD8, 0x6A ), new SKColor( 0xFF, 0xF6, 0xD8 ), new SKColor( 0x22, 0x18, 0x06 ), ParticleKind.Motes ),
		"darkness" => new( new SKColor( 0x7A, 0x3C, 0xC8 ), new SKColor( 0xB4, 0x8C, 0xF0 ), new SKColor( 0x02, 0x00, 0x06 ), ParticleKind.Smoke ),
		"masterless" => new( new SKColor( 0xE6, 0xE6, 0xE6 ), new SKColor( 0xFF, 0xFF, 0xFF ), new SKColor( 0x08, 0x08, 0x08 ), ParticleKind.Motes ),
		_ => new( new SKColor( 0xC8, 0x9C, 0xFF ), new SKColor( 0xFF, 0xFF, 0xFF ), new SKColor( 0x08, 0x06, 0x10 ), ParticleKind.Motes ),
	};

	// ---------------------------------------------------------------- frame

	/// <summary>Draws frame <paramref name="index"/> into an RGBA bitmap of the spec's size.</summary>
	public void Render( int index, SKBitmap target )
	{
		var w = _s.Width;
		var h = _s.Height;
		var t = index / (double)_s.Fps;
		var k = _s.Intensity;
		using var canvas = new SKCanvas( target );
		canvas.Clear( SKColors.Transparent );

		var fadeOut = Math.Clamp( (_s.Seconds - t) / FadeTime, 0, 1 );
		var fadeIn = Math.Clamp( t / 0.18, 0, 1 );
		var fromLeft = !string.Equals( _s.From, "right", StringComparison.OrdinalIgnoreCase );
		var dir = fromLeft ? 1 : -1;

		// Camera shake after the landing.
		var shakeT = t - FlyIn;
		var shake = shakeT is > 0 and < 0.45 ? (1 - shakeT / 0.45) * 22 * k : 0;
		var sx = (float)(Math.Sin( t * 91 ) * shake);
		var sy = (float)(Math.Cos( t * 77 ) * shake * 0.6);
		canvas.Save();
		canvas.Translate( sx, sy );

		// 1. Background: darkened scenery with a slow push and parallax against the character.
		if ( !_s.Transparent )
		{
			canvas.Clear( _look.Dark );
			if ( _background is not null )
			{
				var zoom = 1.08 + 0.06 * Ease.OutCubic( Math.Clamp( t / _s.Seconds, 0, 1 ) );
				var drift = (float)(-dir * 40 * Ease.OutCubic( Math.Clamp( t / 1.2, 0, 1 ) ));
				using var paint = new SKPaint { Color = SKColors.White.WithAlpha( (byte)(255 * fadeIn) ) };
				DrawCover( canvas, _background, w, h, zoom, drift, paint );
			}
			// Mastery tint wash.
			using ( var wash = new SKPaint
			{
				Shader = SKShader.CreateRadialGradient( new SKPoint( w * (float)SubjectX, h * 0.55f ), w * 0.8f,
					new[] { _look.Main.WithAlpha( 70 ), _look.Dark.WithAlpha( 210 ) }, null, SKShaderTileMode.Clamp ),
			} )
				canvas.DrawRect( 0, 0, w, h, wash );
		}

		// 2. Speed lines bursting from behind the character.
		DrawSpeedLines( canvas, t, w, h, k, fadeOut );

		// 3. Back particles.
		DrawParticles( canvas, t, w, h, false, fadeOut );

		// 4. The character: fly-in with a motion trail, then a slow push.
		var landed = Math.Clamp( t / FlyIn, 0, 1 );
		var e = Ease.OutCubic( landed );
		var push = 1 + 0.035 * Math.Clamp( (t - FlyIn) / (_s.Seconds - FlyIn), 0, 1 );
		var scale = (1.3 - 0.3 * e) * push;
		var targetH = h * _s.SubjectScale * scale;
		var targetW = targetH * _subject.Width / _subject.Height;
		var cx = w * SubjectX;
		var startX = fromLeft ? -targetW * 0.6 : w + targetW * 0.6;
		var x = startX + (cx - startX) * e;
		var y = h * 1.05 - targetH; // feet just below the bottom edge, head under the letterbox
		if ( landed < 1 )
		{
			// Ghost trail.
			for ( var g = 3; g >= 1; g-- )
			{
				var ge = Ease.OutCubic( Math.Clamp( (t - g * 0.03) / FlyIn, 0, 1 ) );
				var gx = startX + (cx - startX) * ge;
				using var ghost = new SKPaint { Color = SKColors.White.WithAlpha( (byte)(60 / g) ), ColorFilter = SKColorFilter.CreateBlendMode( _look.Glow, SKBlendMode.SrcIn ) };
				DrawCentered( canvas, _subject, gx, y, targetW, targetH, ghost );
			}
		}
		// Rim glow behind.
		var glowPulse = 0.75 + 0.25 * Math.Sin( t * 6 );
		using ( var gp = new SKPaint { Color = SKColors.White.WithAlpha( (byte)(255 * glowPulse * fadeOut) ), BlendMode = SKBlendMode.Plus } )
			DrawCentered( canvas, _glow, x, y - targetH * 0.03, targetW * 1.06, targetH * 1.06, gp );
		using ( var sp = new SKPaint { Color = SKColors.White.WithAlpha( (byte)(255 * fadeOut) ), FilterQuality = SKFilterQuality.High } )
			DrawCentered( canvas, _subject, x, y, targetW, targetH, sp );

		// 5. Light sweep across the character only.
		var sweep = (t - SweepStart) / SweepTime;
		if ( sweep is > 0 and < 1 )
			DrawSweep( canvas, x, y, targetW, targetH, sweep );

		// 6. Front particles.
		DrawParticles( canvas, t, w, h, true, fadeOut );

		canvas.Restore();

		// 7. Impact flash on landing.
		var flashT = t - FlyIn;
		if ( flashT is > -0.02 and < 0.3 )
		{
			var a = Math.Clamp( 1 - flashT / 0.3, 0, 1 ) * 0.6 * k;
			using var flash = new SKPaint { Color = _look.Glow.WithAlpha( (byte)(255 * a) ), BlendMode = SKBlendMode.Plus };
			canvas.DrawRect( 0, 0, w, h, flash );
		}

		// 8. Letterbox bars.
		if ( !_s.Transparent )
		{
			var bar = (float)(h * 0.09 * Ease.OutCubic( Math.Clamp( t / 0.3, 0, 1 ) ));
			using var black = new SKPaint { Color = SKColors.Black };
			canvas.DrawRect( 0, 0, w, bar, black );
			canvas.DrawRect( 0, h - bar, w, bar, black );
		}

		// 9. Title.
		DrawTitle( canvas, t, w, h, fromLeft, fadeOut );

		// 10. Fade to black at the end (to clear on transparent clips).
		if ( !_s.Transparent && fadeOut < 1 )
		{
			using var fade = new SKPaint { Color = SKColors.Black.WithAlpha( (byte)(255 * (1 - fadeOut)) ) };
			canvas.DrawRect( 0, 0, w, h, fade );
		}
	}

	void DrawSpeedLines( SKCanvas canvas, double t, int w, int h, double k, double fade )
	{
		var on = Math.Clamp( t / 0.25, 0, 1 ) * fade;
		if ( on <= 0 )
			return;
		var centre = new SKPoint( w * (float)SubjectX, h * 0.5f );
		var random = new Random( _s.Seed * 31 );
		var rays = 72;
		var spin = (float)(t * 8);
		var strength = (0.35 + 0.65 * Math.Clamp( 1 - (t - FlyIn) / 1.2, 0, 1 )) * k * on;
		using var paint = new SKPaint { BlendMode = SKBlendMode.Plus, IsAntialias = true };
		for ( var i = 0; i < rays; i++ )
		{
			var angle = (i + random.NextDouble() * 0.6) / rays * 360 + spin * (i % 2 == 0 ? 1 : -0.6f);
			var width = 0.6 + random.NextDouble() * 2.2;
			var flicker = 0.5 + 0.5 * Math.Sin( t * (9 + i % 7) + i );
			var alpha = (byte)Math.Clamp( 150 * strength * flicker, 0, 255 );
			var length = Math.Max( w, h ) * 1.2f;
			var inner = Math.Min( w, h ) * (0.18f + 0.08f * (float)random.NextDouble());
			var color = i % 3 == 0 ? _look.Glow : _look.Main;
			paint.Shader = SKShader.CreateLinearGradient( new SKPoint( 0, inner ), new SKPoint( 0, length ),
				new[] { color.WithAlpha( 0 ), color.WithAlpha( alpha ), color.WithAlpha( 0 ) }, new[] { 0f, 0.25f, 1f }, SKShaderTileMode.Clamp );
			canvas.Save();
			canvas.Translate( centre );
			canvas.RotateDegrees( (float)angle );
			using var path = new SKPath();
			var half = (float)(width * Math.PI / 180 * length * 0.5);
			path.MoveTo( 0, inner );
			path.LineTo( -half, length );
			path.LineTo( half, length );
			path.Close();
			canvas.DrawPath( path, paint );
			canvas.Restore();
		}
	}

	void DrawParticles( SKCanvas canvas, double t, int w, int h, bool front, double fade )
	{
		using var paint = new SKPaint { IsAntialias = true, BlendMode = _look.Particles is ParticleKind.Smoke or ParticleKind.Droplets ? SKBlendMode.SrcOver : SKBlendMode.Plus };
		var appear = Math.Clamp( (t - 0.15) / 0.4, 0, 1 ) * fade;
		foreach ( var p in _particles.Where( p => p.Front == front ) )
		{
			var (px, py, alpha, size, rot) = p.At( t, _look.Particles, w, h );
			alpha *= appear;
			if ( alpha <= 0.01 )
				continue;
			var color = p.Tint ? _look.Glow : _look.Main;
			switch ( _look.Particles )
			{
				case ParticleKind.Smoke:
					paint.Color = _look.Dark.WithAlpha( (byte)(140 * alpha) );
					paint.MaskFilter = SKMaskFilter.CreateBlur( SKBlurStyle.Normal, (float)size * 0.5f );
					canvas.DrawCircle( (float)px, (float)py, (float)size * 2.2f, paint );
					paint.Color = color.WithAlpha( (byte)(40 * alpha) );
					canvas.DrawCircle( (float)px, (float)py, (float)size * 1.2f, paint );
					paint.MaskFilter = null;
					break;
				case ParticleKind.Sparks:
					paint.Color = color.WithAlpha( (byte)(255 * alpha) );
					paint.StrokeWidth = (float)Math.Max( 1.5, size * 0.25 );
					paint.Style = SKPaintStyle.Stroke;
					canvas.DrawLine( (float)px, (float)py, (float)(px - Math.Cos( rot ) * size * 3), (float)(py - Math.Sin( rot ) * size * 3), paint );
					paint.Style = SKPaintStyle.Fill;
					break;
				case ParticleKind.Leaves:
				case ParticleKind.Runes:
					paint.Color = color.WithAlpha( (byte)(220 * alpha) );
					canvas.Save();
					canvas.Translate( (float)px, (float)py );
					canvas.RotateRadians( (float)rot );
					if ( _look.Particles == ParticleKind.Leaves )
						canvas.DrawOval( 0, 0, (float)size * 1.1f, (float)size * 0.45f, paint );
					else
					{
						paint.Style = SKPaintStyle.Stroke;
						paint.StrokeWidth = 2;
						canvas.DrawRect( (float)-size * 0.6f, (float)-size * 0.6f, (float)size * 1.2f, (float)size * 1.2f, paint );
						canvas.DrawLine( (float)-size * 0.6f, 0, (float)size * 0.6f, 0, paint );
						paint.Style = SKPaintStyle.Fill;
					}
					canvas.Restore();
					break;
				default:
					// Motes, embers, snow, wisps, droplets: soft glowing dots.
					paint.Color = color.WithAlpha( (byte)(90 * alpha) );
					paint.MaskFilter = SKMaskFilter.CreateBlur( SKBlurStyle.Normal, (float)size * 0.9f );
					canvas.DrawCircle( (float)px, (float)py, (float)size * 1.8f, paint );
					paint.MaskFilter = null;
					paint.Color = (_look.Particles == ParticleKind.Droplets ? color : SKColors.White).WithAlpha( (byte)(230 * alpha) );
					canvas.DrawCircle( (float)px, (float)py, (float)size * 0.45f, paint );
					break;
			}
		}
	}

	void DrawSweep( SKCanvas canvas, double cx, double top, double width, double height, double progress )
	{
		var rect = new SKRect( (float)(cx - width / 2), (float)top, (float)(cx + width / 2), (float)(top + height) );
		// Paint a bright diagonal band, keep it only where the character is, and add it on top.
		using var layer = new SKPaint { BlendMode = SKBlendMode.Plus };
		canvas.SaveLayer( rect, layer );
		var band = width * 0.35;
		var bx = rect.Left - band + (rect.Width + band * 2) * Ease.InOutSine( progress );
		using ( var light = new SKPaint
		{
			Shader = SKShader.CreateLinearGradient( new SKPoint( (float)(bx - band / 2), rect.Top ), new SKPoint( (float)(bx + band / 2), rect.Top + (float)band * 0.5f ),
				new[] { SKColors.Transparent, _look.Glow.WithAlpha( 120 ), SKColors.White.WithAlpha( 170 ), _look.Glow.WithAlpha( 120 ), SKColors.Transparent },
				new[] { 0f, 0.35f, 0.5f, 0.65f, 1f }, SKShaderTileMode.Clamp ),
		} )
			canvas.DrawRect( rect, light );
		using ( var mask = new SKPaint { BlendMode = SKBlendMode.DstIn } )
			canvas.DrawImage( _subject, rect, mask );
		canvas.Restore();
	}

	void DrawTitle( SKCanvas canvas, double t, int w, int h, bool fromLeft, double fade )
	{
		if ( string.IsNullOrWhiteSpace( _s.Title ) )
			return;
		var p = Math.Clamp( (t - TitleIn) / 0.28, 0, 1 );
		if ( p <= 0 )
			return;
		var e = Ease.OutBack( p );
		var alpha = (byte)(255 * Math.Clamp( p * 3, 0, 1 ) * fade);
		// The text sits on the side opposite the character.
		var textRight = SubjectX < 0.5;
		var size = h * 0.11f;
		using var font = new SKFont( _font, size ) { Edging = SKFontEdging.SubpixelAntialias };
		var title = _s.Title.Trim();
		var textW = Measure( font, title );
		var maxW = w * 0.52f;
		if ( textW > maxW )
		{
			font.ScaleX = maxW / textW;
			textW = maxW;
		}
		var margin = w * 0.05f;
		var tx = textRight ? w - margin - textW : margin;
		var ty = h * 0.78f;
		var slide = (float)((1 - e) * (textRight ? 1 : -1) * w * 0.15);

		// Slanted band.
		var bandP = Ease.OutCubic( Math.Clamp( (t - TitleIn + 0.06) / 0.3, 0, 1 ) );
		using ( var band = new SKPaint
		{
			Shader = SKShader.CreateLinearGradient( new SKPoint( textRight ? w : 0, 0 ), new SKPoint( textRight ? w - w * 0.6f : w * 0.6f, 0 ),
				new[] { _look.Dark.WithAlpha( (byte)(230 * fade) ), _look.Dark.WithAlpha( 0 ) }, null, SKShaderTileMode.Clamp ),
		} )
		using ( var path = new SKPath() )
		{
			var bandW = (float)(w * 0.62 * bandP);
			var top = ty - size * 1.05f;
			var bottom = ty + size * (string.IsNullOrWhiteSpace( _s.Subtitle ) ? 0.45f : 0.95f);
			if ( textRight )
			{
				path.MoveTo( w, top );
				path.LineTo( w - bandW, top );
				path.LineTo( w - bandW - size * 0.5f, bottom );
				path.LineTo( w, bottom );
			}
			else
			{
				path.MoveTo( 0, top );
				path.LineTo( bandW + size * 0.5f, top );
				path.LineTo( bandW, bottom );
				path.LineTo( 0, bottom );
			}
			path.Close();
			canvas.DrawPath( path, band );
			using var edge = new SKPaint { Color = _look.Main.WithAlpha( (byte)(220 * fade) ), StrokeWidth = 3, IsAntialias = true };
			canvas.DrawLine( textRight ? w - bandW : 0, top, textRight ? w : bandW + size * 0.5f, top, edge );
		}

		canvas.Save();
		canvas.Translate( slide, 0 );
		using ( var glow = new SKPaint { Color = _look.Main.WithAlpha( alpha ), MaskFilter = SKMaskFilter.CreateBlur( SKBlurStyle.Normal, size * 0.18f ), IsAntialias = true } )
			canvas.DrawText( title, tx, ty, font, glow );
		using ( var stroke = new SKPaint { Color = SKColors.Black.WithAlpha( alpha ), Style = SKPaintStyle.Stroke, StrokeWidth = size * 0.07f, IsAntialias = true } )
			canvas.DrawText( title, tx, ty, font, stroke );
		using ( var fill = new SKPaint
		{
			IsAntialias = true,
			Shader = SKShader.CreateLinearGradient( new SKPoint( 0, ty - size ), new SKPoint( 0, ty ),
				new[] { SKColors.White.WithAlpha( alpha ), _look.Glow.WithAlpha( alpha ) }, null, SKShaderTileMode.Clamp ),
		} )
			canvas.DrawText( title, tx, ty, font, fill );
		if ( !string.IsNullOrWhiteSpace( _s.Subtitle ) )
		{
			using var small = new SKFont( _font, size * 0.42f );
			var subW = Measure( small, _s.Subtitle );
			using var sub = new SKPaint { Color = _look.Glow.WithAlpha( alpha ), IsAntialias = true };
			canvas.DrawText( _s.Subtitle, textRight ? w - margin - subW : margin, ty + size * 0.62f, small, sub );
		}
		canvas.Restore();
	}

	// ---------------------------------------------------------------- helpers

	static float Measure( SKFont font, string text )
	{
		using var paint = new SKPaint { Typeface = font.Typeface, TextSize = font.Size, TextScaleX = font.ScaleX };
		return paint.MeasureText( text );
	}

	static void DrawCover( SKCanvas canvas, SKImage image, int w, int h, double zoom, float driftX, SKPaint paint )
	{
		var scale = Math.Max( (double)w / image.Width, (double)h / image.Height ) * zoom;
		var dw = image.Width * scale;
		var dh = image.Height * scale;
		var rect = SKRect.Create( (float)((w - dw) / 2 + driftX), (float)((h - dh) / 2), (float)dw, (float)dh );
		canvas.DrawImage( image, rect, paint );
	}

	static void DrawCentered( SKCanvas canvas, SKImage image, double cx, double top, double width, double height, SKPaint paint )
	{
		canvas.DrawImage( image, SKRect.Create( (float)(cx - width / 2), (float)top, (float)width, (float)height ), paint );
	}

	/// <summary>Crops away fully transparent borders so the character's size means their visible size.</summary>
	public static SKBitmap Trim( SKBitmap source )
	{
		using var rgba = source.Copy( SKColorType.Rgba8888 );
		var px = rgba.GetPixelSpan();
		int minX = rgba.Width, minY = rgba.Height, maxX = -1, maxY = -1;
		for ( var y = 0; y < rgba.Height; y++ )
			for ( var x = 0; x < rgba.Width; x++ )
				if ( px[(y * rgba.Width + x) * 4 + 3] > 24 )
				{
					if ( x < minX ) minX = x;
					if ( x > maxX ) maxX = x;
					if ( y < minY ) minY = y;
					if ( y > maxY ) maxY = y;
				}
		if ( maxX < 0 )
			return rgba.Copy();
		var bounds = new SKRectI( minX, minY, maxX + 1, maxY + 1 );
		var result = new SKBitmap( bounds.Width, bounds.Height, SKColorType.Rgba8888, SKAlphaType.Premul );
		using var canvas = new SKCanvas( result );
		canvas.Clear( SKColors.Transparent );
		canvas.DrawBitmap( rgba, bounds, new SKRect( 0, 0, bounds.Width, bounds.Height ) );
		return result;
	}

	/// <summary>A soft coloured silhouette, drawn behind the character as a rim glow.</summary>
	static SKImage MakeGlow( SKBitmap subject, SKColor color )
	{
		var pad = (int)(subject.Height * 0.03);
		using var surface = SKSurface.Create( new SKImageInfo( subject.Width + pad * 2, subject.Height + pad * 2, SKColorType.Rgba8888, SKAlphaType.Premul ) );
		var canvas = surface.Canvas;
		canvas.Clear( SKColors.Transparent );
		using var paint = new SKPaint
		{
			ColorFilter = SKColorFilter.CreateBlendMode( color, SKBlendMode.SrcIn ),
			ImageFilter = SKImageFilter.CreateBlur( pad * 0.6f, pad * 0.6f ),
		};
		canvas.DrawBitmap( subject, pad, pad, paint );
		return surface.Snapshot();
	}

	/// <summary>The scenery, softly blurred so the sharp character stands out (depth of field).</summary>
	static SKImage MakeBackground( SKBitmap background, SKBitmap hole, SKColor dark )
	{
		using var surface = SKSurface.Create( new SKImageInfo( background.Width, background.Height, SKColorType.Rgba8888, SKAlphaType.Premul ) );
		var canvas = surface.Canvas;
		using ( var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur( background.Width / 260f, background.Width / 260f ) } )
			canvas.DrawBitmap( background, 0, 0, paint );
		if ( hole is not null )
		{
			// Fill the character's own shape (grown and softened) with darkness, then blur it into smoke.
			var grow = background.Width / 40f;
			var rect = new SKRect( 0, 0, background.Width, background.Height );
			using var fill = new SKPaint
			{
				ColorFilter = SKColorFilter.CreateBlendMode( dark, SKBlendMode.SrcIn ),
				ImageFilter = SKImageFilter.CreateBlur( grow, grow, SKImageFilter.CreateDilate( (int)grow, (int)grow ) ),
			};
			canvas.DrawBitmap( hole, rect, fill );
			canvas.DrawBitmap( hole, rect, fill );
		}
		return surface.Snapshot();
	}

	public void Dispose()
	{
		_subject.Dispose();
		_glow.Dispose();
		_background?.Dispose();
	}

	sealed class Particle
	{
		public bool Front;
		public bool Tint;
		double _x, _y, _speed, _size, _phase, _life;

		public static Particle Make( Random r, bool front ) => new()
		{
			Front = front,
			Tint = r.NextDouble() < 0.5,
			_x = r.NextDouble(),
			_y = r.NextDouble(),
			_speed = 0.6 + r.NextDouble() * 0.9,
			_size = (front ? 5 : 2.5) + r.NextDouble() * (front ? 6 : 3),
			_phase = r.NextDouble() * Math.PI * 2,
			_life = 1.2 + r.NextDouble() * 1.6,
		};

		/// <summary>Position, opacity, size and angle at time t.</summary>
		public (double X, double Y, double Alpha, double Size, double Angle) At( double t, ParticleKind kind, int w, int h )
		{
			var depth = Front ? 1.6 : 0.8;
			var scale = h / 1080.0;
			var size = _size * scale * (kind == ParticleKind.Smoke ? 7 : 1);
			var cycle = (t / _life + _phase) % 1.0;
			var alpha = Math.Sin( cycle * Math.PI );
			double x = _x * w, y = _y * h, angle = _phase;
			switch ( kind )
			{
				case ParticleKind.Embers:
					y = h - ((_y * h + t * 260 * _speed * depth * scale) % (h * 1.2));
					x += Math.Sin( t * 2 + _phase * 3 ) * 30 * scale;
					break;
				case ParticleKind.Snow:
					y = (_y * h + t * 120 * _speed * depth * scale) % (h * 1.1) - h * 0.05;
					x += Math.Sin( t * 1.3 + _phase * 5 ) * 40 * scale - t * 60 * scale;
					x = ((x % w) + w) % w;
					break;
				case ParticleKind.Sparks:
					angle = _phase * 2;
					x = (_x * w + Math.Cos( angle ) * t * 700 * _speed * scale) % w;
					y = (_y * h + Math.Sin( angle ) * t * 700 * _speed * scale) % h;
					x = (x + w) % w;
					y = (y + h) % h;
					alpha = cycle < 0.15 ? 1 : 0;
					break;
				case ParticleKind.Leaves:
					y = (_y * h + t * 90 * _speed * depth * scale) % (h * 1.1);
					x = ((_x * w + t * 140 * _speed * scale + Math.Sin( t * 2 + _phase ) * 50 * scale) % w + w) % w;
					angle = t * 2.5 * _speed + _phase;
					break;
				case ParticleKind.Runes:
					y = h - ((_y * h + t * 70 * _speed * scale) % h);
					angle = t * 0.8 + _phase;
					break;
				case ParticleKind.Droplets:
					y = (_y * h + t * 340 * _speed * depth * scale) % (h * 1.1);
					size *= 0.8;
					break;
				case ParticleKind.Smoke:
					x = ((_x * w + t * 50 * _speed * scale * (Front ? 1 : -1)) % w + w) % w;
					y = h * (0.55 + _y * 0.5) - t * 30 * scale;
					alpha *= 0.9;
					break;
				default: // motes, wisps
					y = h - ((_y * h + t * 80 * _speed * depth * scale) % (h * 1.1));
					x += Math.Sin( t * 1.5 + _phase * 4 ) * 35 * scale;
					break;
			}
			return (x, y, alpha, size, angle);
		}
	}
}

static class Ease
{
	public static double OutCubic( double x ) => 1 - Math.Pow( 1 - x, 3 );
	public static double InOutSine( double x ) => -(Math.Cos( Math.PI * x ) - 1) / 2;
	public static double OutBack( double x )
	{
		const double c1 = 1.70158;
		const double c3 = c1 + 1;
		return 1 + c3 * Math.Pow( x - 1, 3 ) + c1 * Math.Pow( x - 1, 2 );
	}
}
