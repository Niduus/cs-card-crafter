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
}
