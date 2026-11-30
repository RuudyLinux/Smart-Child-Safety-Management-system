using ChildGuard.Domain.Enums;

namespace ChildGuard.Domain.Entities;

/// <summary>
/// One student scan on a trip and everything decided about it: the RFID result, the checkpoint the server derived
/// from the trip direction and stop, and (at home stops) the live guardian face outcome. Refused attempts are kept
/// too, so the audit shows every refusal and its reason. No image or embedding is ever stored here.
/// </summary>
public class TripHandover
{
    public int TripHandoverId { get; set; }
    public int BusTripId { get; set; }
    public BusTrip Trip { get; set; } = default!;
    /// <summary>Null when the card did not identify a student.</summary>
    public int? StudentId { get; set; }
    public Student? Student { get; set; }
    public int? RfidCardId { get; set; }
    public RfidCard? RfidCard { get; set; }
    /// <summary>Masked card UID as scanned (never the full UID).</summary>
    public string MaskedCardUid { get; set; } = default!;
    public int? RouteStopId { get; set; }
    public RouteStop? Stop { get; set; }
    /// <summary>The checkpoint this scan is for, derived on the server. Null when the scan was refused before that.</summary>
    public JourneyEventType? EventType { get; set; }
    public bool RequiresGuardianFace { get; set; }
    public HandoverState State { get; set; }
    /// <summary>Machine-readable refusal code, e.g. "CARD_REVOKED", "WRONG_STOP", "FACE_UNAUTHORISED".</summary>
    public string? RejectCode { get; set; }
    public string? RejectMessage { get; set; }

    public int? GuardianId { get; set; }
    public Guardian? Guardian { get; set; }
    public double? MatchScore { get; set; }
    public LivenessResult? LivenessResult { get; set; }
    public int? VerificationSessionId { get; set; }
    public int FaceAttempts { get; set; }

    public int? JourneyEventId { get; set; }
    public JourneyEvent? JourneyEvent { get; set; }

    /// <summary>Client idempotency key for the scan, unique per trip: a resend returns this row.</summary>
    public string ScanId { get; set; } = default!;
    /// <summary>When the phone captured the scan (offline scans are sent later).</summary>
    public DateTime? ClientRecordedAt { get; set; }
    public DateTime ReceivedAt { get; set; }
    public bool SubmittedOffline { get; set; }
    public DateTime? DecidedAt { get; set; }
    /// <summary>For AwaitingFace: after this the face step can no longer complete.</summary>
    public DateTime? ExpiresAt { get; set; }

    public uint Version { get; set; }
}
