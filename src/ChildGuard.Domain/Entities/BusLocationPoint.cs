using ChildGuard.Domain.Enums;

namespace ChildGuard.Domain.Entities;

/// <summary>
/// One GPS fix the driver app recorded during a trip. Append-only. Only <see cref="LocationFlag.Ok"/> points are used as
/// the bus's position; low-accuracy and suspicious (impossible jump) points are kept for the record but never shown as
/// where the bus is.
/// </summary>
public class BusLocationPoint
{
    public long BusLocationPointId { get; set; }
    public int BusTripId { get; set; }
    public BusTrip Trip { get; set; } = default!;
    public int BusId { get; set; }
    public Bus Bus { get; set; } = default!;
    /// <summary>When the phone took the fix (UTC).</summary>
    public DateTime RecordedAt { get; set; }
    /// <summary>When the server received it (UTC).</summary>
    public DateTime ReceivedAt { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double? AccuracyMeters { get; set; }
    public double? SpeedMps { get; set; }
    public double? HeadingDegrees { get; set; }
    public LocationFlag Flag { get; set; }
}
