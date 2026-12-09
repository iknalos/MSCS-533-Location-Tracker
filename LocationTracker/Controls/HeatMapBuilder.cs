namespace LocationTracker.Controls;

/// <summary>One square of the heat-map grid: where it is, how many points fell in it, and how "hot" it is.</summary>
/// <param name="Latitude">Average latitude of the points in the cell.</param>
/// <param name="Longitude">Average longitude of the points in the cell.</param>
/// <param name="Count">Number of recorded points in the cell.</param>
/// <param name="Intensity">0 (visited once) to 1 (the most-visited cell).</param>
public readonly record struct HeatCell(double Latitude, double Longitude, int Count, double Intensity);

/// <summary>
/// Turns a list of positions into heat-map cells. This class has no UI code, so the
/// binning and the color scale can be tested on their own.
/// </summary>
public static class HeatMapBuilder
{
    /// <summary>Meters per degree of latitude (close enough everywhere for a few-km grid).</summary>
    public const double MetersPerDegreeLatitude = 111_320;

    /// <summary>Smallest and largest automatic cell size, in meters.</summary>
    public const double MinAutoCellMeters = 10;
    public const double MaxAutoCellMeters = 2_000;

    /// <summary>
    /// Groups the points into square cells of <paramref name="cellSizeMeters"/> and returns one
    /// <see cref="HeatCell"/> per non-empty cell, coolest first so the hottest cells are drawn on top.
    /// </summary>
    public static IReadOnlyList<HeatCell> Build(IReadOnlyList<(double Latitude, double Longitude)> points, double cellSizeMeters)
    {
        if (points.Count == 0)
        {
            return Array.Empty<HeatCell>();
        }

        if (cellSizeMeters <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cellSizeMeters), "Cell size must be positive.");
        }

        // Equirectangular projection around the mean latitude: accurate enough for city-sized areas.
        double meanLatitude = points.Average(p => p.Latitude);
        double metersPerDegreeLongitude = MetersPerDegreeLatitude * Math.Cos(meanLatitude * Math.PI / 180);

        var bins = new Dictionary<(long Row, long Column), (double SumLat, double SumLon, int Count)>();
        foreach (var (lat, lon) in points)
        {
            var key = ((long)Math.Floor(lat * MetersPerDegreeLatitude / cellSizeMeters),
                       (long)Math.Floor(lon * metersPerDegreeLongitude / cellSizeMeters));
            bins.TryGetValue(key, out var bin);
            bins[key] = (bin.SumLat + lat, bin.SumLon + lon, bin.Count + 1);
        }

        int maxCount = bins.Values.Max(b => b.Count);
        return bins.Values
                   .Select(b => new HeatCell(b.SumLat / b.Count, b.SumLon / b.Count, b.Count, IntensityFor(b.Count, maxCount)))
                   .OrderBy(c => c.Intensity)
                   .ToList();
    }

    /// <summary>
    /// Log scale from 0 (one visit) to 1 (the busiest cell), so one place where the user stood still
    /// for an hour does not wash every other cell out to the same cold color.
    /// </summary>
    public static double IntensityFor(int count, int maxCount)
    {
        if (maxCount <= 1 || count <= 1)
        {
            return 0;
        }

        return Math.Log(count) / Math.Log(maxCount);
    }

    /// <summary>
    /// Picks a cell size from the size of the recorded area, so the heat map stays readable
    /// whether the user walked around a block or drove across a city (about 35 cells across).
    /// </summary>
    public static double AutoCellSize(IReadOnlyList<(double Latitude, double Longitude)> points)
    {
        if (points.Count < 2)
        {
            return MinAutoCellMeters * 3;
        }

        double minLat = points.Min(p => p.Latitude), maxLat = points.Max(p => p.Latitude);
        double minLon = points.Min(p => p.Longitude), maxLon = points.Max(p => p.Longitude);
        double meanLat = (minLat + maxLat) / 2;
        double heightMeters = (maxLat - minLat) * MetersPerDegreeLatitude;
        double widthMeters = (maxLon - minLon) * MetersPerDegreeLatitude * Math.Cos(meanLat * Math.PI / 180);

        return Math.Clamp(Math.Max(heightMeters, widthMeters) / 35, MinAutoCellMeters, MaxAutoCellMeters);
    }

    /// <summary>
    /// Classic heat-map color scale: blue (cold) → cyan → green → yellow → red (hot).
    /// </summary>
    public static Color ColorFor(double intensity)
    {
        intensity = Math.Clamp(intensity, 0, 1);
        (double At, float R, float G, float B)[] stops =
        {
            (0.00, 0.00f, 0.20f, 1.00f), // blue
            (0.25, 0.00f, 0.85f, 1.00f), // cyan
            (0.50, 0.10f, 0.85f, 0.10f), // green
            (0.75, 1.00f, 0.85f, 0.00f), // yellow
            (1.00, 0.90f, 0.05f, 0.05f), // red
        };

        for (int i = 1; i < stops.Length; i++)
        {
            if (intensity <= stops[i].At)
            {
                var (a, b) = (stops[i - 1], stops[i]);
                float t = (float)((intensity - a.At) / (b.At - a.At));
                return new Color(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
            }
        }

        return new Color(stops[^1].R, stops[^1].G, stops[^1].B);
    }
}
