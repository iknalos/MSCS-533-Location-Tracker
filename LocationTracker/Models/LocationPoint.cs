using SQLite;

namespace LocationTracker.Models;

/// <summary>
/// One recorded position of the user. Each instance is one row in the SQLite
/// table "location_points".
/// </summary>
[Table("location_points")]
public class LocationPoint
{
    /// <summary>Row id, assigned by SQLite.</summary>
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    /// <summary>Latitude in decimal degrees (WGS 84).</summary>
    public double Latitude { get; set; }

    /// <summary>Longitude in decimal degrees (WGS 84).</summary>
    public double Longitude { get; set; }

    /// <summary>Horizontal accuracy reported by the device, in meters, or null when unknown.</summary>
    public double? AccuracyMeters { get; set; }

    /// <summary>When the position was measured, in UTC.</summary>
    [Indexed]
    public DateTime TimestampUtc { get; set; }
}
