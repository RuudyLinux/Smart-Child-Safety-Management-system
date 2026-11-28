using ChildGuard.Domain.Enums;

namespace ChildGuard.Domain.Entities;

/// <summary>
/// An emergency a driver reported from the driver app. Never deleted; acknowledged and resolved by the school office,
/// each step recorded with who and when.
/// </summary>
public class BusEmergency
{
    public int BusEmergencyId { get; set; }
    public int DriverId { get; set; }
    public Driver Driver { get; set; } = default!;
    public int BusId { get; set; }
    public Bus Bus { get; set; } = default!;
    /// <summary>The trip open when it was reported, if any.</summary>
    public int? BusTripId { get; set; }
    public BusTrip? Trip { get; set; }
    public EmergencyType Type { get; set; }
    public string? Description { get; set; }

    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? AccuracyMeters { get; set; }
    /// <summary>When the position was taken.</summary>
    public DateTime? LocationRecordedAt { get; set; }
    /// <summary>Phone = from the report; LastTripFix = the trip's last good GPS fix because the phone sent none.</summary>
    public string? LocationSource { get; set; }

    /// <summary>The phone's own idempotency key: a resend returns the original report.</summary>
    public string ClientReportId { get; set; } = default!;
    public DateTime? ReportedAt { get; set; }
    public DateTime ReceivedAt { get; set; }

    public EmergencyStatus Status { get; set; } = EmergencyStatus.Open;
    public DateTime? AcknowledgedAt { get; set; }
    public int? AcknowledgedByAdminId { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public int? ResolvedByAdminId { get; set; }
    public string? Resolution { get; set; }

    /// <summary>How many admin emails were sent and how many guardians notified (for the office's view).</summary>
    public int AdminEmailsSent { get; set; }
    public int AdminEmailsFailed { get; set; }
    public int GuardiansNotified { get; set; }

    public uint Version { get; set; }
}
