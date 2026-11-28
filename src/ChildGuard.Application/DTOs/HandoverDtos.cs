using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.DTOs;

/// <param name="ScanId">Client idempotency key (unique per trip). A resend returns the original result.</param>
/// <param name="ClientRecordedAt">When the phone captured the tap. Used as the event time only for an offline scan.</param>
/// <param name="Offline">True when the scan was queued while the phone had no connection. Only RFID-only school-stop scans may be.</param>
public record TripScanRequest(string CardUid, int StopId, string ScanId, DateTime? ClientRecordedAt = null, bool Offline = false);

/// <summary>
/// The server's decision on one scan. Only <c>State == Authorized</c> means a checkpoint was recorded; AwaitingFace means
/// the RFID step passed and the live guardian face step is still required.
/// </summary>
public record TripHandoverDto(
    int HandoverId, int TripId, HandoverState State, JourneyEventType? EventType, bool RequiresGuardianFace,
    int? StudentId, string? StudentName, string? Grade, string MaskedCardUid, int? StopId, string? StopName,
    string? RejectCode, string? Message,
    int? GuardianId, string? GuardianName, string? GuardianRelationship, double? MatchScore,
    DateTime ReceivedAt, DateTime? ClientRecordedAt, DateTime? EventTime, DateTime? ExpiresAt,
    int FaceAttemptsLeft, List<HandoverGuardianDto> ExpectedGuardians, bool SubmittedOffline);

/// <summary>A guardian who may complete this handover (active and pickup-authorised for this student).</summary>
public record HandoverGuardianDto(int GuardianId, string FullName, string? Relationship);

/// <summary>A live face attempt: the handover after it, plus the layered face result (never images or embeddings).</summary>
public record HandoverFaceResultDto(TripHandoverDto Handover, VerificationAttemptResultDto? Face);
