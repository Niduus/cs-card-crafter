// Copyright (c) 2026 Niduus. All rights reserved.
namespace CsArtMaker.Engine;

/// <summary>One billed Google call: a painted picture or a likeness check.</summary>
public sealed class SpendEntry
{
	public DateTime Time { get; set; } = DateTime.Now;
	/// <summary>"paint" or "check".</summary>
	public string Kind { get; set; } = "paint";
	public string Model { get; set; } = "";
	public string Size { get; set; } = "";
	/// <summary>Estimated US dollars.</summary>
	public double Cost { get; set; }
	public int InputTokens { get; set; }
	public int OutputTokens { get; set; }
	/// <summary>What it was for, e.g. "Nyxara the Maledictus, try 2 of 3".</summary>
	public string For { get; set; } = "";
}

/// <summary>
/// What online painting has cost, kept in spend.json in the Art Maker folder, so the app can show this month's
/// total and stop at the monthly cap. These are ESTIMATES from the price table below (or the price set in
/// Settings): Google's billing page in AI Studio is the real bill.
/// </summary>
public static class NanoSpend
{
	/// <summary>
	/// Estimated price per picture (US dollars) by model and size. From third-party price lists (Dec 2026), not
	/// Google's own page, which couldn't be checked from here; Settings > "Price per picture" overrides them.
	/// </summary>
	public static double PicturePrice( string model, string size, double overridePrice = 0 )
	{
		if ( overridePrice > 0 )
			return overridePrice;
		var big = size == "4K";
		var small = size == "1K";
		model ??= "";
		if ( model.Contains( "nano-banana-3" ) )
			return big ? 0.113 : small ? 0.034 : 0.050;
		if ( model.Contains( "3-pro-image" ) || model.Contains( "banana-pro" ) )
			return big ? 0.24 : 0.134;
		if ( model.Contains( "flash-image" ) )
			return big ? 0.101 : small ? 0.045 : 0.067;
		return big ? 0.24 : 0.134;
	}

	/// <summary>Estimated price of one likeness check (a flash text model reading about a dozen pictures).</summary>
	public static double CheckPrice( int inputTokens, int outputTokens ) =>
		inputTokens <= 0 && outputTokens <= 0 ? 0.005 : inputTokens * 0.30 / 1_000_000 + outputTokens * 2.50 / 1_000_000;

	static string File( ArtHome home ) => Path.Combine( home.Root, "spend.json" );

	static readonly object Gate = new();

	public static List<SpendEntry> All( ArtHome home )
	{
		lock ( Gate )
			return System.IO.File.Exists( File( home ) ) ? ArtHome.ReadJson<List<SpendEntry>>( File( home ) ) ?? new() : new();
	}

	public static void Add( ArtHome home, SpendEntry entry )
	{
		lock ( Gate )
		{
			var all = System.IO.File.Exists( File( home ) ) ? ArtHome.ReadJson<List<SpendEntry>>( File( home ) ) ?? new() : new();
			all.Add( entry );
			ArtHome.WriteJson( File( home ), all );
		}
	}

	public static List<SpendEntry> ThisMonth( ArtHome home )
	{
		var now = DateTime.Now;
		return All( home ).Where( e => e.Time.Year == now.Year && e.Time.Month == now.Month ).ToList();
	}

	public static double MonthTotal( ArtHome home ) => ThisMonth( home ).Sum( e => e.Cost );

	/// <summary>"This month: $1.20 of your $5.00 cap (22 pictures, 30 checks). Estimate; Google's billing page is the real bill."</summary>
	public static string Summary( ArtHome home, QualitySettings q )
	{
		var month = ThisMonth( home );
		var total = month.Sum( e => e.Cost );
		var cap = q?.NanoMonthlyCap ?? 0;
		var pictures = month.Count( e => e.Kind == "paint" );
		var checks = month.Count( e => e.Kind == "check" );
		return $"This month: {Money( total )}" + (cap > 0 ? $" of your {Money( cap )} cap" : " (no cap)")
			+ $" ({pictures} picture{(pictures == 1 ? "" : "s")}, {checks} check{(checks == 1 ? "" : "s")}). Estimate; Google's billing page is the real bill.";
	}

	public static string Money( double dollars ) => "$" + dollars.ToString( dollars < 1 ? "0.000" : "0.00", System.Globalization.CultureInfo.InvariantCulture );

	/// <summary>Throws before a call that would go over the monthly cap.</summary>
	public static void EnsureRoom( ArtHome home, QualitySettings q, double next, string what )
	{
		var cap = q?.NanoMonthlyCap ?? 0;
		if ( cap <= 0 )
			return;
		var total = MonthTotal( home );
		if ( total + next > cap + 1e-9 )
			throw new SpendCapException( $"Stopped before {what}: this month's online spend is {Money( total )} and the next call (about {Money( next )}) would pass your {Money( cap )} monthly cap. Raise the cap in Settings > Online painting to go on." );
	}
}

/// <summary>The monthly cap stopped a call (nothing was sent to Google).</summary>
public sealed class SpendCapException : InvalidOperationException
{
	public SpendCapException( string message ) : base( message ) { }
}
