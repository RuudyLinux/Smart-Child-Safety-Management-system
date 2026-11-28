using ChildGuard.Domain.Enums;

namespace ChildGuard.Domain.Entities;

/// <summary>
/// A phone activated for a driver. The phone holds a 256-bit secret; only its SHA-256 is stored. A driver token
/// names its device, and the token stops working as soon as the device is revoked. Never deleted.
/// </summary>
public class DriverDevice
{
    public int DriverDeviceId { get; set; }
    public int DriverId { get; set; }
    public Driver Driver { get; set; } = default!;
    public string TokenHash { get; set; } = default!;
    public string? Label { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime LastUsedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public bool IsActive => RevokedAt is null;
}

/// <summary>Single-use code an admin issues so a driver can activate a phone. Only its SHA-256 is stored.</summary>
public class DriverActivationCode
{
    public int DriverActivationCodeId { get; set; }
    public int DriverId { get; set; }
    public Driver Driver { get; set; } = default!;
    public string CodeHash { get; set; } = default!;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    /// <summary>Set when a newer code replaced this one before use.</summary>
    public DateTime? SupersededAt { get; set; }
    public int CreatedByAdminId { get; set; }
}

/// <summary>A safety discrepancy found on a trip (for example a student still on board at trip end). Resolved by an admin, never deleted.</summary>
public class TripDiscrepancy
{
    public int TripDiscrepancyId { get; set; }
    public int BusTripId { get; set; }
    public BusTrip Trip { get; set; } = default!;
    public int StudentId { get; set; }
    public Student Student { get; set; } = default!;
    public TripDiscrepancyKind Kind { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public int? ResolvedByAdminId { get; set; }
    public string? Resolution { get; set; }
}
