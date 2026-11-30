using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Interfaces;

/// <summary>A liveness challenge: a random single-use token and the head movements to ask for.</summary>
public sealed record LiveChallenge(string Token, IReadOnlyList<string> Steps);

public interface ILiveChallengeGenerator
{
    LiveChallenge Create();
}

/// <summary>
/// The desk's layered face verification. A session belongs to the admin who opened it and to one student;
/// everything is judged on the server from the raw images, and the client only supplies bytes.
/// </summary>
public interface IVerificationSessionService
{
    /// <summary>Opens a session for a student and lists the guardians the desk may verify for them.</summary>
    Task<Result<VerificationSessionDto>> StartAsync(int studentId, int adminId, CancellationToken ct = default);

    /// <summary>
    /// Image quality, face detection, identity among this student's guardians, and authorisation, for a webcam
    /// still or a gallery file. Never establishes liveness, so the result is at best "live verification required".
    /// </summary>
    Task<Result<VerificationAttemptResultDto>> IdentifyAsync(int sessionId, int adminId, SessionIdentifyRequest request, CancellationToken ct = default);

    /// <summary>Issues a fresh random head-movement challenge (replacing any earlier one) valid for a short time and one submission.</summary>
    Task<Result<LiveChallengeDto>> IssueChallengeAsync(int sessionId, int adminId, CancellationToken ct = default);

    /// <summary>
    /// Judges a webcam burst against the challenge: quality, identity, authorisation and liveness together. Only when
    /// every layer passes does it create a pending verification for an administrator to approve or reject.
    /// </summary>
    Task<Result<VerificationAttemptResultDto>> LiveVerifyAsync(int sessionId, int adminId, LiveVerifyRequest request, CancellationToken ct = default);

    /// <summary>Opens a driver-owned session for one bus handover (live path only).</summary>
    Task<Result<VerificationSessionDto>> StartForDriverAsync(int studentId, int driverId, int tripHandoverId, CancellationToken ct = default);

    Task<Result<LiveChallengeDto>> IssueChallengeAsync(int sessionId, VerificationOwner owner, CancellationToken ct = default);

    /// <summary>Same layers and thresholds for every owner. A driver pass creates no desk verification and always requires liveness.</summary>
    Task<Result<VerificationAttemptResultDto>> LiveVerifyAsync(int sessionId, VerificationOwner owner, LiveVerifyRequest request, CancellationToken ct = default);
}

/// <summary>Who a verification session belongs to: the admin at the desk or the driver of a bus trip. Exactly one.</summary>
public sealed record VerificationOwner(AppRole Role, int Id)
{
    public static VerificationOwner Admin(int adminId) => new(AppRole.Admin, adminId);
    public static VerificationOwner Driver(int driverId) => new(AppRole.Driver, driverId);

    public bool IsDriver => Role == AppRole.Driver;

    public FaceActor Actor => IsDriver ? new FaceActor("Driver", Id) : FaceActor.Admin(Id);

    public bool Owns(Domain.Entities.VerificationSession session) => IsDriver
        ? session.DriverId == Id && session.CreatedByAdminId is null
        : session.CreatedByAdminId == Id && session.DriverId is null;
}
