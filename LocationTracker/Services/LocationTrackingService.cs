using System.Diagnostics;
using LocationTracker.Models;

namespace LocationTracker.Services;

/// <summary>
/// Listens to the device's GPS while the app is in the foreground and saves every
/// usable position to the <see cref="LocationDatabase"/>.
/// </summary>
public class LocationTrackingService
{
    /// <summary>How often the device is asked for a new position.</summary>
    public static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(5);

    /// <summary>Fixes less accurate than this (in meters) are ignored, so the heat map is not smeared by noise.</summary>
    public const double MaxAcceptedAccuracyMeters = 100;

    private readonly LocationDatabase _database;

    public LocationTrackingService(LocationDatabase database)
    {
        _database = database;
    }

    /// <summary>Raised after a new location has been saved to the database.</summary>
    public event EventHandler<LocationPoint>? LocationRecorded;

    /// <summary>True while the service is listening for location updates.</summary>
    public bool IsTracking { get; private set; }

    /// <summary>
    /// Asks for location permission if needed and starts listening for updates.
    /// Returns false if the user denied permission or the device has no location service.
    /// Must be called on the UI thread, because it may show the permission dialog.
    /// </summary>
    public async Task<bool> StartAsync()
    {
        if (IsTracking)
        {
            return true;
        }

        if (!await EnsurePermissionAsync())
        {
            return false;
        }

        Geolocation.LocationChanged += OnLocationChanged;
        try
        {
            var request = new GeolocationListeningRequest(GeolocationAccuracy.Best, UpdateInterval);
            IsTracking = await Geolocation.StartListeningForegroundAsync(request);
        }
        catch (FeatureNotEnabledException)
        {
            // Location services are switched off in the device settings.
            IsTracking = false;
        }

        if (!IsTracking)
        {
            Geolocation.LocationChanged -= OnLocationChanged;
        }

        return IsTracking;
    }

    /// <summary>Stops listening for location updates.</summary>
    public void Stop()
    {
        if (!IsTracking)
        {
            return;
        }

        Geolocation.StopListeningForeground();
        Geolocation.LocationChanged -= OnLocationChanged;
        IsTracking = false;
    }

    /// <summary>Returns true when the app may read the location (asks the user if it has not been decided yet).</summary>
    public static async Task<bool> EnsurePermissionAsync()
    {
        var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
        if (status != PermissionStatus.Granted)
        {
            status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
        }

        return status == PermissionStatus.Granted;
    }

    /// <summary>The device's last known position, used to center the map before any point is recorded.</summary>
    public static async Task<Location?> GetLastKnownLocationAsync()
    {
        try
        {
            return await Geolocation.GetLastKnownLocationAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Could not read the last known location: {ex.Message}");
            return null;
        }
    }

    // Saves each new position. async void is acceptable here because it is an event handler;
    // every exception is caught so a failed write cannot crash the app.
    private async void OnLocationChanged(object? sender, GeolocationLocationChangedEventArgs e)
    {
        var location = e.Location;
        if (location.Accuracy is > MaxAcceptedAccuracyMeters)
        {
            return;
        }

        var point = new LocationPoint
        {
            Latitude = location.Latitude,
            Longitude = location.Longitude,
            AccuracyMeters = location.Accuracy,
            TimestampUtc = location.Timestamp.UtcDateTime,
        };

        try
        {
            await _database.SaveAsync(point);
            LocationRecorded?.Invoke(this, point);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Could not save location: {ex.Message}");
        }
    }
}
