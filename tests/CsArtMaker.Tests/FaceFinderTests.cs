// Copyright (c) 2026 Niduus. All rights reserved.
using CsArtMaker.Imaging;
using Xunit;

namespace CsArtMaker.Tests;

public class FaceFinderTests
{
	[Fact]
	public void PriorsMatchTheModelsOutputCount()
	{
		// 640x640: (80*80 + 40*40 + 20*20) * 2 anchors = 16800, as RetinaFace outputs.
		Assert.Equal( 16800, FaceFinder.Priors( 640, 640 ).Count );
	}

	[Fact]
	public void OverlappingFindsMergeToTheSurest()
	{
		var merged = FaceFinder.Merge( new List<FoundFace>
		{
			new( new Box( 100, 100, 50, 60 ), 0.9f ),
			new( new Box( 102, 101, 49, 60 ), 0.99f ),
			new( new Box( 400, 100, 50, 60 ), 0.95f ),
		} );
		Assert.Equal( 2, merged.Count );
		Assert.Equal( 0.99f, merged[0].Score );
	}

	/// <summary>Runs the real model when a copy is given (CS_FACE_MODEL + CS_FACE_PICTURE); skipped otherwise.</summary>
	[Fact]
	public void FindsAPaintedFace()
	{
		var model = Environment.GetEnvironmentVariable( "CS_FACE_MODEL" );
		var picture = Environment.GetEnvironmentVariable( "CS_FACE_PICTURE" );
		if ( string.IsNullOrEmpty( model ) || !File.Exists( model ) || string.IsNullOrEmpty( picture ) || !File.Exists( picture ) )
			return;
		using var bmp = Pictures.Load( picture );
		var faces = FaceFinder.Find( bmp, model );
		Assert.NotEmpty( faces );
		Console.WriteLine( string.Join( "; ", faces.Select( f => $"{f.Box} {f.Score:0.00}" ) ) );
	}

	[Fact]
	public void AlignMapsLandmarksExactlyForAPureMoveTurnScale()
	{
		var from = new[] { new SkiaSharp.SKPoint( 10, 10 ), new SkiaSharp.SKPoint( 30, 10 ), new SkiaSharp.SKPoint( 20, 20 ), new SkiaSharp.SKPoint( 12, 28 ), new SkiaSharp.SKPoint( 28, 28 ) };
		// Scale 2, rotate 90 degrees, move (100, 50): (x, y) -> (100 - 2y, 50 + 2x).
		var to = from.Select( p => new SkiaSharp.SKPoint( 100 - 2 * p.Y, 50 + 2 * p.X ) ).ToArray();
		var m = FaceStamp.Align( from, to );
		for ( var i = 0; i < from.Length; i++ )
		{
			var q = m.MapPoint( from[i] );
			Assert.InRange( q.X, to[i].X - 0.01, to[i].X + 0.01 );
			Assert.InRange( q.Y, to[i].Y - 0.01, to[i].Y + 0.01 );
		}
	}

	[Fact]
	public void TurnedHeadsAreNotStamped()
	{
		SkiaSharp.SKPoint[] Face( float noseX ) => new[] { new SkiaSharp.SKPoint( 0, 0 ), new SkiaSharp.SKPoint( 40, 0 ), new SkiaSharp.SKPoint( noseX, 20 ), new SkiaSharp.SKPoint( 5, 35 ), new SkiaSharp.SKPoint( 35, 35 ) };
		var front = new FoundFace( new Box( 0, 0, 50, 60 ), 1, Face( 20 ) );
		var slight = new FoundFace( new Box( 0, 0, 50, 60 ), 1, Face( 25 ) );
		var side = new FoundFace( new Box( 0, 0, 50, 60 ), 1, Face( 38 ) );
		Assert.True( FaceStamp.Fits( slight, front ) );
		Assert.False( FaceStamp.Fits( side, front ) );
	}

	/// <summary>Real stamp when CS_FACE_MODEL, CS_FACE_PICTURE and CS_FACE_REF are given (writes CS_FACE_OUT).</summary>
	[Fact]
	public void StampsTheReferenceFace()
	{
		var model = Environment.GetEnvironmentVariable( "CS_FACE_MODEL" );
		var picture = Environment.GetEnvironmentVariable( "CS_FACE_PICTURE" );
		var reference = Environment.GetEnvironmentVariable( "CS_FACE_REF" );
		var output = Environment.GetEnvironmentVariable( "CS_FACE_OUT" );
		if ( new[] { model, picture, reference, output }.Any( string.IsNullOrEmpty ) || !File.Exists( model ) )
			return;
		using var pic = Pictures.Load( picture );
		using var refPic = Pictures.Load( reference );
		var target = FaceFinder.Find( pic, model ).OrderByDescending( f => f.Box.Width * f.Box.Height ).First();
		var refFace = FaceFinder.Find( refPic, model ).OrderByDescending( f => f.Box.Width * f.Box.Height ).First();
		Assert.True( FaceStamp.Fits( target, refFace ), $"turn {target.Turn} vs {refFace.Turn}" );
		using var stamped = FaceStamp.Stamp( pic, target, refPic, refFace );
		using var lit = FaceStamp.Relight( pic, stamped, Math.Max( 4, target.EyeDistance * 0.18f ) );
		Pictures.SavePng( lit, output );
	}
}
