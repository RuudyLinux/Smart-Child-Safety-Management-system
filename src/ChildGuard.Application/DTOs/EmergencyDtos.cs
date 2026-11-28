using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.DTOs;

/// <param name="ClientReportId">The phone's idempotency key for this report (a resend returns the original).</param>
/// <param name="Latitude">With <paramref name="Longitude"/>: the phone's position when reporting (both or neither).</param>
/// <param name="BusId">Only needed when the driver drives more than one bus and no trip is open.</param>
public record ReportEmergencyRequest(string ClientReportId, EmergencyType Type, string? Description = null,
    double? Latitude = null, double? Longitude = null, double? Accuracy = null, DateTime? LocationRecordedAt = null,
    DateTime? ReportedAt = null, int? BusId = null);

public record ResolveEmergencyRequest(string Resolution);

public record EmergencyDto(
    int EmergencyId, EmergencyType Type, EmergencyStatus Status, string? Description,
    int BusId, string BusNumber, string? RegistrationNumber, int DriverId, string DriverName, string? DriverPhone,
    int? TripId, TripDirection? TripDirection,
    double? Latitude, double? Longitude, double? AccuracyMeters, DateTime? LocationRecordedAt, string? LocationSource,
    DateTime? ReportedAt, DateTime ReceivedAt,
    DateTime? AcknowledgedAt, int? AcknowledgedByAdminId, DateTime? ResolvedAt, int? ResolvedByAdminId, string? Resolution,
    int AdminEmailsSent, int AdminEmailsFailed, int GuardiansNotified);
