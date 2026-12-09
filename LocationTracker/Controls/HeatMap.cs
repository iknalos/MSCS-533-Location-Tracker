using LocationTracker.Models;
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Maps;
using Map = Microsoft.Maui.Controls.Maps.Map;

namespace LocationTracker.Controls;

/// <summary>
/// The .NET MAUI <see cref="Map"/> extended into a heat map. Recorded points are grouped into
/// grid cells, and each cell is drawn as a colored circle: blue where the user passed once,
/// red where they spent the most time. A thin line shows the order in which places were visited.
/// </summary>
public class HeatMap : Map
{
    /// <summary>Cell size in meters. 0 (the default) picks a size from the recorded area.</summary>
    public static readonly BindableProperty CellSizeMetersProperty = BindableProperty.Create(
        nameof(CellSizeMeters), typeof(double), typeof(HeatMap), 0.0,
        propertyChanged: (bindable, _, _) => ((HeatMap)bindable).Redraw());

    /// <summary>Whether to draw the path between consecutive points.</summary>
    public static readonly BindableProperty ShowPathProperty = BindableProperty.Create(
        nameof(ShowPath), typeof(bool), typeof(HeatMap), true,
        propertyChanged: (bindable, _, _) => ((HeatMap)bindable).Redraw());

    /// <summary>Opacity of the heat circles (0 to 1).</summary>
    public static readonly BindableProperty HeatOpacityProperty = BindableProperty.Create(
        nameof(HeatOpacity), typeof(float), typeof(HeatMap), 0.6f,
        propertyChanged: (bindable, _, _) => ((HeatMap)bindable).Redraw());

    private readonly List<LocationPoint> _points = new();

    public double CellSizeMeters
    {
        get => (double)GetValue(CellSizeMetersProperty);
        set => SetValue(CellSizeMetersProperty, value);
    }

    public bool ShowPath
    {
        get => (bool)GetValue(ShowPathProperty);
        set => SetValue(ShowPathProperty, value);
    }

    public float HeatOpacity
    {
        get => (float)GetValue(HeatOpacityProperty);
        set => SetValue(HeatOpacityProperty, value);
    }

    /// <summary>Number of points currently shown.</summary>
    public int PointCount => _points.Count;

    /// <summary>Replaces all shown points (for example after loading them from the database).</summary>
    public void SetPoints(IEnumerable<LocationPoint> points)
    {
        _points.Clear();
        _points.AddRange(points);
        Redraw();
    }

    /// <summary>Adds one newly recorded point and redraws the heat map.</summary>
    public void AddPoint(LocationPoint point)
    {
        _points.Add(point);
        Redraw();
    }

    /// <summary>Moves and zooms the map so every recorded point is visible.</summary>
    public void ZoomToPoints()
    {
        if (_points.Count == 0)
        {
            return;
        }

        double minLat = _points.Min(p => p.Latitude), maxLat = _points.Max(p => p.Latitude);
        double minLon = _points.Min(p => p.Longitude), maxLon = _points.Max(p => p.Longitude);
        var center = new Location((minLat + maxLat) / 2, (minLon + maxLon) / 2);

        // 30% padding around the points, and never closer than about 400 m across.
        const double minSpanDegrees = 0.004;
        double latSpan = Math.Max((maxLat - minLat) * 1.3, minSpanDegrees);
        double lonSpan = Math.Max((maxLon - minLon) * 1.3, minSpanDegrees);
        MoveToRegion(new MapSpan(center, latSpan, lonSpan));
    }

    /// <summary>Rebuilds the circles and the path from the current points.</summary>
    public void Redraw()
    {
        MapElements.Clear();
        if (_points.Count > 0)
        {
            AddHeatElements();
        }

        // Tell the map handler the element list is complete, so it can draw it in one pass.
        Handler?.UpdateValue(nameof(Microsoft.Maui.Maps.IMap.Elements));
    }

    private void AddHeatElements()
    {

        var coordinates = _points.Select(p => (p.Latitude, p.Longitude)).ToList();
        double cellSize = CellSizeMeters > 0 ? CellSizeMeters : HeatMapBuilder.AutoCellSize(coordinates);

        if (ShowPath && _points.Count > 1)
        {
            var path = new Polyline
            {
                StrokeColor = Color.FromRgba(81, 43, 212, 140), // app purple, semi-transparent
                StrokeWidth = 3,
            };
            foreach (var p in _points)
            {
                path.Geopath.Add(new Location(p.Latitude, p.Longitude));
            }

            MapElements.Add(path);
        }

        // Circles wider than the cell overlap their neighbors, which blends the grid
        // into a continuous heat surface instead of a checkerboard.
        var radius = Distance.FromMeters(cellSize * 0.8);
        foreach (var cell in HeatMapBuilder.Build(coordinates, cellSize))
        {
            var color = HeatMapBuilder.ColorFor(cell.Intensity);
            MapElements.Add(new Circle
            {
                Center = new Location(cell.Latitude, cell.Longitude),
                Radius = radius,
                FillColor = color.WithAlpha(HeatOpacity),
                StrokeColor = color.WithAlpha(Math.Min(1f, HeatOpacity + 0.3f)),
                StrokeWidth = 1,
            });
        }
    }
}
