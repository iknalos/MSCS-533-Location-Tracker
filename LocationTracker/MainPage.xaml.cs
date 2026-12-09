using LocationTracker.Models;
using LocationTracker.Services;
using Microsoft.Maui.Maps;

namespace LocationTracker;

/// <summary>
/// Shows the saved locations as a heat map and lets the user start, stop and clear tracking.
/// </summary>
public partial class MainPage : ContentPage
{
    private readonly LocationDatabase _database;
    private readonly LocationTrackingService _tracker;
    private bool _loaded;

    public MainPage(LocationDatabase database, LocationTrackingService tracker)
    {
        InitializeComponent();
        _database = database;
        _tracker = tracker;
        _tracker.LocationRecorded += OnLocationRecorded;
    }

    /// <summary>Loads the saved points once, when the page first appears.</summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        try
        {
            var points = await _database.GetAllAsync();
            HeatMapView.SetPoints(points);
            if (points.Count > 0)
            {
                HeatMapView.ZoomToPoints();
            }
            else if (await LocationTrackingService.GetLastKnownLocationAsync() is { } here)
            {
                HeatMapView.MoveToRegion(MapSpan.FromCenterAndRadius(here, Distance.FromKilometers(1)));
            }
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Database error", $"Saved locations could not be loaded: {ex.Message}", "OK");
        }

        UpdateStatus();
    }

    private async void OnTrackClicked(object? sender, EventArgs e)
    {
        if (_tracker.IsTracking)
        {
            _tracker.Stop();
        }
        else if (await _tracker.StartAsync())
        {
            // The blue "you are here" dot needs the permission, so it is switched on only now.
            HeatMapView.IsShowingUser = true;
        }
        else
        {
            await DisplayAlertAsync("Location unavailable",
                "Allow location access and switch on location services to record where you go.", "OK");
        }

        UpdateStatus();
    }

    private async void OnClearClicked(object? sender, EventArgs e)
    {
        bool confirm = await DisplayAlertAsync("Clear history",
            $"Delete all {HeatMapView.PointCount} saved locations?", "Delete", "Cancel");
        if (!confirm)
        {
            return;
        }

        await _database.ClearAsync();
        HeatMapView.SetPoints(Array.Empty<LocationPoint>());
        UpdateStatus();
    }

    // Location updates can arrive on a background thread; the map must be changed on the UI thread.
    private void OnLocationRecorded(object? sender, LocationPoint point)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            bool first = HeatMapView.PointCount == 0;
            HeatMapView.AddPoint(point);
            if (first)
            {
                HeatMapView.MoveToRegion(MapSpan.FromCenterAndRadius(
                    new Location(point.Latitude, point.Longitude), Distance.FromMeters(500)));
            }

            UpdateStatus();
        });
    }

    private void UpdateStatus()
    {
        int count = HeatMapView.PointCount;
        string saved = count == 1 ? "1 location saved" : $"{count:N0} locations saved";
        StatusLabel.Text = _tracker.IsTracking ? $"Tracking... {saved}" : saved;
        TrackButton.Text = _tracker.IsTracking ? "Stop" : "Start tracking";
    }
}
