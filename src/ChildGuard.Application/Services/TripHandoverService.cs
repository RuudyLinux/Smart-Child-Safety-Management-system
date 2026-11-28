using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Services;

/// <summary>Machine-readable reasons a handover was refused. Stable: the driver app maps them to icons.</summary>
public static class HandoverCodes
{
    public const string TripNotActive = "TRIP_NOT_ACTIVE";
    public const string StopInvalid = "STOP_INVALID";
    public const string CardUnknown = "CARD_UNKNOWN";
    public const string CardRevoked = "CARD_REVOKED";
    public const string CardUnassigned = "CARD_UNASSIGNED";
    public const string StudentInactive = "STUDENT_INACTIVE";
    public const string WrongBus = "WRONG_BUS";
    public const string StopNotAssigned = "STOP_NOT_ASSIGNED";
    public const string WrongStop = "WRONG_STOP";
    public const string NotOnBus = "NOT_ON_BUS";
    public const string JourneyState = "JOURNEY_STATE";
    public const string AlreadyRecorded = "ALREADY_RECORDED";
    public const string OfflineNotAllowed = "OFFLINE_NOT_ALLOWED";
    public const string ClockInvalid = "CLOCK_INVALID";
    public const string NoGuardianFace = "NO_GUARDIAN_FACE";
    public const string FaceFailed = "FACE_FAILED";
    public const string Expired = "EXPIRED";
}

/// <summary>
/// The bus handover workflow (see <see cref="ITripHandoverService"/>).
///
///   Direction  Stop     Checkpoint        Guardian face
///   ToSchool   Regular  BusBoarding       required (student's PickupStopId only)
///   ToSchool   School   SchoolArrival     not required (must have boarded on this trip)
///   FromSchool School   SchoolDeparture   not required
///   FromSchool Regular  BusDropoff        required (student's DropStopId only, must have left school on this trip)
///
/// Face checks run through the existing layered VerificationSessionService with a driver-owned session. Every check
/// that matters is repeated under the student's journey lock immediately before the checkpoint is written, so a card
/// revoked, a trip paused or a student moved to another bus while the guardian was at the camera still blocks it.
/// Guardians are notified only after the checkpoint is committed.
/// </summary>
public class TripHandoverService : ITripHandoverService
{
    public const string HandoverNotFound = "Handover not found.";
    /// <summary>How far a phone clock may run ahead of the server, or a scan precede the trip start.</summary>
    public static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(2);

    private readonly ITripRepository _trips;
    private readonly IJourneyRepository _journey;
    private readonly IStudentRepository _students;
    private readonly JourneyValidationService _validation;
    private readonly IVerificationSessionService _sessions;
    private readonly INotificationRepository _notifications;
    private readonly IPushNotificationSender _push;
    private readonly SchoolClock _clock;
    private readonly FaceVerificationOptions _faceOptions;
    private readonly IAuditTrail _audit;

    public TripHandoverService(ITripRepository trips, IJourneyRepository journey, IStudentRepository students, JourneyValidationService validation,
        IVerificationSessionService sessions, INotificationRepository notifications, IPushNotificationSender push, SchoolClock clock,
        FaceVerificationOptions faceOptions, IAuditTrail? audit = null)
    {
        _trips = trips;
        _journey = journey;
        _students = students;
        _validation = validation;
        _sessions = sessions;
        _notifications = notifications;
        _push = push;
        _clock = clock;
        _faceOptions = faceOptions;
        _audit = audit ?? NullAuditTrail.Instance;
    }

    private sealed record Refusal(string Code, string Message);

    // ------------------------------------------------------------------ scan (RFID step)

    public async Task<Result<TripHandoverDto>> ScanAsync(int driverId, int tripId, TripScanRequest request, CancellationToken ct = default)
    {
        var uid = request.CardUid?.Trim() ?? "";
        var scanId = request.ScanId?.Trim() ?? "";
        if (uid.Length == 0 || uid.Length > 100) return Result<TripHandoverDto>.Failure("Scan a card.");
        if (scanId.Length == 0 || scanId.Length > 64) return Result<TripHandoverDto>.Failure("Each scan needs a scan id of up to 64 characters.");

        var trip = await _trips.GetTripAsync(tripId, ct);
        if (trip is null || trip.DriverId != driverId) return Result<TripHandoverDto>.Failure(TripService.TripNotFound);

        // A resend of a scan the phone already submitted (lost response, offline retry): the original stands.
        var existing = await _trips.GetHandoverByScanIdAsync(trip.BusTripId, scanId, ct);
        if (existing is not null) return Result<TripHandoverDto>.Success(await ToDtoAsync(existing, ct));

        var now = _clock.UtcNow;
        var h = new TripHandover
        {
            BusTripId = trip.BusTripId, Trip = trip, MaskedCardUid = MaskForStorage(uid), ScanId = scanId,
            ClientRecordedAt = request.ClientRecordedAt?.ToUniversalTime(), ReceivedAt = now, SubmittedOffline = request.Offline
        };

        if (trip.State != TripState.Active)
            return await RejectNewAsync(h, HandoverCodes.TripNotActive,
                trip.State == TripState.Paused ? "The trip is paused. Resume it to scan." : "This trip has ended.", ct);

        var stop = await _trips.GetStopAsync(request.StopId, ct);
        if (stop is null || stop.RouteId != trip.RouteId || stop.Status != RecordStatus.Active)
            return await RejectNewAsync(h, HandoverCodes.StopInvalid, "That stop is not an active stop on this trip's route.", ct);
        h.RouteStopId = stop.RouteStopId;
        h.Stop = stop;

        var card = await _trips.GetCardByUidAsync(uid, ct);
        if (card is null) return await RejectNewAsync(h, HandoverCodes.CardUnknown, "This card is not registered.", ct);
        h.RfidCardId = card.RfidCardId;
        var cardRefusal = CardRefusal(card, null);
        if (cardRefusal is not null) return await RejectNewAsync(h, cardRefusal.Code, cardRefusal.Message, ct);

        var student = await _students.GetByIdAsync(card.StudentId!.Value, ct);
        h.StudentId = card.StudentId;
        if (student is null || student.Status != RecordStatus.Active)
            return await RejectNewAsync(h, HandoverCodes.StudentInactive, "This student's record is not active.", ct);

        var (eventType, needsFace) = Derive(trip.Direction, stop.Kind);
        h.EventType = eventType;
        h.RequiresGuardianFace = needsFace;

        var placement = await PlacementRefusalAsync(trip, student, stop, eventType, ct);
        if (placement is not null) return await RejectNewAsync(h, placement.Code, placement.Message, ct);

        if (needsFace && request.Offline)
            return await RejectNewAsync(h, HandoverCodes.OfflineNotAllowed,
                "A home pickup or drop-off needs a live guardian check and cannot be recorded offline. Scan again while connected.", ct);

        var eventTime = now;
        if (request.Offline)
        {
            if (h.ClientRecordedAt is not DateTime at || at > now + ClockTolerance || at < trip.StartedAt - ClockTolerance)
                return await RejectNewAsync(h, HandoverCodes.ClockInvalid,
                    "The phone's time for this offline scan is missing or outside the trip. Scan the card again.", ct);
            eventTime = at;
        }

        var journeyRefusal = await JourneyRefusalAsync(trip, student, eventType, eventTime, ct);
        if (journeyRefusal is not null) return await RejectNewAsync(h, journeyRefusal.Code, journeyRefusal.Message, ct);

        if (!needsFace)
            return await CommitAsync(h, isNew: true, eventTime, ct);

        // Home stop: the RFID step passed. A second tap of the same card while its face step is open returns that step.
        var open = await _trips.GetAwaitingHandoverAsync(trip.BusTripId, student.StudentId, ct);
        if (open is not null)
        {
            if (open.ExpiresAt > now && open.RouteStopId == stop.RouteStopId)
                return Result<TripHandoverDto>.Success(await ToDtoAsync(open, ct));
            Close(open, HandoverState.Expired, HandoverCodes.Expired, "Replaced by a newer scan.", now);
        }

        h.State = HandoverState.AwaitingFace;
        h.ExpiresAt = now + _faceOptions.SessionLifetime;
        await _trips.AddHandoverAsync(h, ct);
        if (!await TrySaveNewAsync(ct))
            return await ExistingOrRetryAsync(trip.BusTripId, scanId, ct);

        var session = await _sessions.StartForDriverAsync(student.StudentId, driverId, h.TripHandoverId, ct);
        if (!session.Succeeded)
        {
            Close(h, HandoverState.Rejected, HandoverCodes.StudentInactive, session.Error!, now);
            await _trips.SaveChangesAsync(ct);
            return Result<TripHandoverDto>.Success(await ToDtoAsync(h, ct));
        }
        if (!session.Value!.Guardians.Any(g => g.FaceRegistered))
        {
            Close(h, HandoverState.Rejected, HandoverCodes.NoGuardianFace,
                $"No authorised guardian of {student.FullName} has a registered face. The school office must register one.", now);
            await _trips.SaveChangesAsync(ct);
            return Result<TripHandoverDto>.Success(await ToDtoAsync(h, ct));
        }
        h.VerificationSessionId = session.Value.SessionId;
        h.Version++;
        _audit.Record(new AuditEvent("TripScanAwaitingFace", "TripHandover", h.TripHandoverId,
            $"{student.FullName}: card accepted at {stop.Name}; guardian face required") { StudentId = student.StudentId });
        await _trips.SaveChangesAsync(ct);
        return Result<TripHandoverDto>.Success(await ToDtoAsync(h, ct));
    }

    // ------------------------------------------------------------------ face step

    public async Task<Result<LiveChallengeDto>> IssueChallengeAsync(int driverId, int handoverId, CancellationToken ct = default)
    {
        var (h, error) = await LoadForFaceAsync(driverId, handoverId, ct);
        if (h is null) return Result<LiveChallengeDto>.Failure(error!);
        return await _sessions.IssueChallengeAsync(h.VerificationSessionId!.Value, VerificationOwner.Driver(driverId), ct);
    }

    public async Task<Result<HandoverFaceResultDto>> LiveVerifyAsync(int driverId, int handoverId, LiveVerifyRequest request, CancellationToken ct = default)
    {
        var (h, error) = await LoadForFaceAsync(driverId, handoverId, ct);
        if (h is null) return Result<HandoverFaceResultDto>.Failure(error!);

        var face = await _sessions.LiveVerifyAsync(h.VerificationSessionId!.Value, VerificationOwner.Driver(driverId), request, ct);
        if (!face.Succeeded) return Result<HandoverFaceResultDto>.Failure(face.Error!);
        var v = face.Value!;

        h.FaceAttempts++;
        h.MatchScore = v.Score;
        h.LivenessResult = v.Liveness;
        h.Version++;

        if (v.Verified && v.Guardian is not null)
        {
            h.GuardianId = v.Guardian.GuardianId;
            var committed = await CommitAsync(h, isNew: false, _clock.UtcNow, ct);
            return committed.Succeeded
                ? Result<HandoverFaceResultDto>.Success(new HandoverFaceResultDto(committed.Value!, v))
                : Result<HandoverFaceResultDto>.Failure(committed.Error!);
        }

        if (v.AttemptsRemaining <= 0)
            Close(h, HandoverState.Rejected, HandoverCodes.FaceFailed, $"Guardian not verified: {v.Message}", _clock.UtcNow);
        _audit.Record(new AuditEvent("TripFaceAttemptFailed", "TripHandover", h.TripHandoverId, $"Guardian face not verified ({v.Outcome})")
        { StudentId = h.StudentId });
        await _trips.SaveChangesAsync(ct);
        return Result<HandoverFaceResultDto>.Success(new HandoverFaceResultDto(await ToDtoAsync(h, ct), v));
    }

    public async Task<Result<TripHandoverDto>> GetAsync(int driverId, int handoverId, CancellationToken ct = default)
    {
        var h = await _trips.GetHandoverAsync(handoverId, ct);
        var trip = h is null ? null : await _trips.GetTripAsync(h.BusTripId, ct);
        return trip is null || trip.DriverId != driverId
            ? Result<TripHandoverDto>.Failure(HandoverNotFound)
            : Result<TripHandoverDto>.Success(await ToDtoAsync(h!, ct));
    }

    public async Task<Result<List<TripHandoverDto>>> ListAsync(int driverId, int tripId, CancellationToken ct = default)
    {
        var trip = await _trips.GetTripAsync(tripId, ct);
        if (trip is null || trip.DriverId != driverId) return Result<List<TripHandoverDto>>.Failure(TripService.TripNotFound);
        var list = new List<TripHandoverDto>();
        foreach (var h in await _trips.ListHandoversAsync(tripId, ct)) list.Add(await ToDtoAsync(h, ct));
        return Result<List<TripHandoverDto>>.Success(list);
    }

    public async Task<List<TripHandoverDto>> ListForTripAsync(int tripId, CancellationToken ct = default)
    {
        var list = new List<TripHandoverDto>();
        foreach (var h in await _trips.ListHandoversAsync(tripId, ct)) list.Add(await ToDtoAsync(h, ct));
        return list;
    }

    // ------------------------------------------------------------------ commit

    /// <summary>Re-checks everything under the student's journey lock, then writes the checkpoint and the handover together.</summary>
    private async Task<Result<TripHandoverDto>> CommitAsync(TripHandover h, bool isNew, DateTime eventTime, CancellationToken ct)
    {
        var studentId = h.StudentId!.Value;
        JourneyEvent? created;
        Refusal? refusal;
        try
        {
            (created, refusal) = await _journey.RunSerializedForStudentAsync(studentId, async lockCt =>
            {
                // Fresh reads: another request may have paused the trip or revoked the card while the guardian was at the camera.
                var trip = await _trips.GetTripAsync(h.BusTripId, lockCt);
                if (trip is null || await _trips.GetTripStateAsync(h.BusTripId, lockCt) != TripState.Active)
                    return ((JourneyEvent?)null, new Refusal(HandoverCodes.TripNotActive, "The trip is no longer active."));
                var cardState = await _trips.GetCardStateAsync(h.RfidCardId!.Value, lockCt);
                var cardRefusal = cardState is not { } cs ? new Refusal(HandoverCodes.CardUnknown, "This card is no longer registered.")
                    : CardRefusal(new RfidCard { Status = cs.Status, StudentId = cs.StudentId }, studentId);
                if (cardRefusal is not null) return (null, cardRefusal);
                var student = await _students.GetByIdAsync(studentId, lockCt);
                if (student is null || student.Status != RecordStatus.Active)
                    return (null, new Refusal(HandoverCodes.StudentInactive, "This student's record is not active."));
                var stop = await _trips.GetStopAsync(h.RouteStopId!.Value, lockCt);
                if (stop is null || stop.Status != RecordStatus.Active)
                    return (null, new Refusal(HandoverCodes.StopInvalid, "That stop is no longer active."));
                var placement = await PlacementRefusalAsync(trip, student, stop, h.EventType!.Value, lockCt);
                if (placement is not null) return (null, placement);
                var journeyRefusal = await JourneyRefusalAsync(trip, student, h.EventType!.Value, eventTime, lockCt);
                if (journeyRefusal is not null) return (null, journeyRefusal);

                var e = new JourneyEvent
                {
                    StudentId = studentId, RfidCardId = h.RfidCardId, EventType = h.EventType!.Value, Timestamp = eventTime,
                    Source = EventSource.DriverApp, BusTripId = trip.BusTripId, Trip = trip, CreatedAt = _clock.UtcNow
                };
                await JourneyTransportSnapshot.StampAsync(_journey, e, lockCt);
                await _journey.AddJourneyEventAsync(e, lockCt);
                if (e.EventType is JourneyEventType.SchoolArrival or JourneyEventType.SchoolDeparture)
                {
                    var (date, time) = _clock.ToSchoolDateTime(eventTime);
                    await _journey.AddAttendanceAsync(new Attendance
                    {
                        StudentId = studentId, RfidCardId = h.RfidCardId, RecordedAtUtc = eventTime, Date = date, Time = time,
                        EventType = e.EventType == JourneyEventType.SchoolArrival ? AttendanceEventType.SchoolArrival : AttendanceEventType.SchoolDeparture
                    }, lockCt);
                }

                h.State = HandoverState.Authorized;
                h.DecidedAt = _clock.UtcNow;
                h.JourneyEvent = e;
                h.ExpiresAt = null;
                h.Version++;
                if (isNew) await _trips.AddHandoverAsync(h, lockCt);
                _audit.Record(new AuditEvent("TripHandoverAuthorized", "TripHandover", isNew ? null : h.TripHandoverId,
                    $"{student.FullName}: {JourneyEventNames.Label(e.EventType)} recorded at {stop.Name}"
                    + (h.GuardianId is int g ? $" (guardian {g} verified)" : " (school stop, RFID)")) { StudentId = studentId, GuardianId = h.GuardianId });
                await _journey.SaveChangesAsync(lockCt);
                h.JourneyEventId = e.JourneyEventId;
                return (e, (Refusal?)null);
            }, ct);
        }
        catch (ConcurrencyConflictException) when (isNew)
        {
            return await ExistingOrRetryAsync(h.BusTripId, h.ScanId, ct);
        }

        if (created is null)
        {
            if (isNew) return await RejectNewAsync(h, refusal!.Code, refusal.Message, ct);
            Close(h, HandoverState.Rejected, refusal!.Code, refusal.Message, _clock.UtcNow);
            await _trips.SaveChangesAsync(ct);
            return Result<TripHandoverDto>.Success(await ToDtoAsync(h, ct));
        }

        await NotifyAsync(h, created, ct);
        return Result<TripHandoverDto>.Success(await ToDtoAsync(h, ct));
    }

    // ------------------------------------------------------------------ rules

    public static (JourneyEventType Event, bool NeedsGuardianFace) Derive(TripDirection direction, RouteStopKind kind) => (direction, kind) switch
    {
        (TripDirection.ToSchool, RouteStopKind.School) => (JourneyEventType.SchoolArrival, false),
        (TripDirection.FromSchool, RouteStopKind.School) => (JourneyEventType.SchoolDeparture, false),
        (TripDirection.ToSchool, _) => (JourneyEventType.BusBoarding, true),
        _ => (JourneyEventType.BusDropoff, true)
    };

    private static Refusal? CardRefusal(RfidCard card, int? expectedStudentId)
    {
        if (card.Status != RfidCardStatus.Active)
            return new(HandoverCodes.CardRevoked, $"This card is marked {card.Status} and cannot be used.");
        if (card.StudentId is null)
            return new(HandoverCodes.CardUnassigned, "This card is not assigned to a student.");
        if (expectedStudentId is int id && card.StudentId != id)
            return new(HandoverCodes.CardUnassigned, "This card was reassigned to another student.");
        return null;
    }

    /// <summary>Right bus, the student's own home stop, and (for the second checkpoint of a trip) on board this trip.</summary>
    private async Task<Refusal?> PlacementRefusalAsync(BusTrip trip, Student student, RouteStop stop, JourneyEventType eventType, CancellationToken ct)
    {
        var assignment = await _journey.GetActiveBusAssignmentAsync(student.StudentId, ct);
        if (assignment is null || assignment.BusId != trip.BusId)
            return new(HandoverCodes.WrongBus, "This student is not assigned to this bus.");

        if (eventType is JourneyEventType.BusBoarding or JourneyEventType.BusDropoff)
        {
            var pickup = eventType == JourneyEventType.BusBoarding;
            var issue = pickup ? StopAssignmentRules.PickupIssue(assignment, trip.RouteId) : StopAssignmentRules.DropIssue(assignment, trip.RouteId);
            if (issue is not null) return new(HandoverCodes.StopNotAssigned, issue);
            var assigned = pickup ? assignment.PickupStop! : assignment.DropStop!;
            if (assigned.RouteStopId != stop.RouteStopId)
                return new(HandoverCodes.WrongStop,
                    $"{student.FullName}'s {(pickup ? "pickup" : "drop-off")} stop is {assigned.Name}, not {stop.Name}.");
        }

        if (eventType == JourneyEventType.SchoolArrival
            && !await _trips.HasTripEventAsync(trip.BusTripId, student.StudentId, JourneyEventType.BusBoarding, ct))
            return new(HandoverCodes.NotOnBus, $"{student.FullName} did not board on this trip.");
        if (eventType == JourneyEventType.BusDropoff
            && !await _trips.HasTripEventAsync(trip.BusTripId, student.StudentId, JourneyEventType.SchoolDeparture, ct))
            return new(HandoverCodes.NotOnBus, $"{student.FullName} did not board at school on this trip.");
        return null;
    }

    private async Task<Refusal?> JourneyRefusalAsync(BusTrip trip, Student student, JourneyEventType eventType, DateTime eventTime, CancellationToken ct)
    {
        var last = await _journey.GetLastEventSinceAsync(student.StudentId, _clock.StartOfDayUtc(trip.ServiceDate), ct);
        if (last?.EventType == eventType)
            return new(HandoverCodes.AlreadyRecorded, $"{student.FullName}: {JourneyEventNames.Label(eventType)} is already recorded.");
        var check = _validation.ValidateNextEvent(last?.EventType, eventType);
        if (!check.Succeeded) return new(HandoverCodes.JourneyState, check.Error!);
        if (last is not null && eventTime < last.Timestamp)
            return new(HandoverCodes.JourneyState, "This scan is older than the student's latest recorded checkpoint.");
        return null;
    }

    // ------------------------------------------------------------------ helpers

    private async Task<(TripHandover? Handover, string? Error)> LoadForFaceAsync(int driverId, int handoverId, CancellationToken ct)
    {
        var h = await _trips.GetHandoverAsync(handoverId, ct);
        var trip = h is null ? null : await _trips.GetTripAsync(h.BusTripId, ct);
        if (h is null || trip is null || trip.DriverId != driverId) return (null, HandoverNotFound);
        if (h.State != HandoverState.AwaitingFace || h.VerificationSessionId is null)
            return (null, h.State == HandoverState.Authorized ? "This handover is already recorded." : "This handover is closed. Scan the card again.");
        var now = _clock.UtcNow;
        if (h.ExpiresAt is not DateTime until || now > until)
        {
            Close(h, HandoverState.Expired, HandoverCodes.Expired, "The guardian check was not completed in time.", now);
            await _trips.SaveChangesAsync(ct);
            return (null, "The guardian check timed out. Scan the card again.");
        }
        if (trip.State != TripState.Active) return (null, "The trip is paused. Resume it to continue.");
        return (h, null);
    }

    /// <summary>The masked UID, at most 40 characters (the column size): leading stars dropped, last four kept.</summary>
    private static string MaskForStorage(string uid)
    {
        var masked = RfidMasking.Mask(uid);
        return masked.Length <= 40 ? masked : masked[^40..];
    }

    private static void Close(TripHandover h, HandoverState state, string code, string message, DateTime now)
    {
        h.State = state;
        h.RejectCode = code;
        h.RejectMessage = message.Length > 300 ? message[..300] : message;
        h.DecidedAt = now;
        h.ExpiresAt = null;
        h.Version++;
    }

    private async Task<Result<TripHandoverDto>> RejectNewAsync(TripHandover h, string code, string message, CancellationToken ct)
    {
        Close(h, HandoverState.Rejected, code, message, _clock.UtcNow);
        await _trips.AddHandoverAsync(h, ct);
        _audit.Record(new AuditEvent("TripScanRejected", "TripHandover", null, $"Trip {h.BusTripId} scan refused: {code}")
        { StudentId = h.StudentId, Reason = message });
        if (!await TrySaveNewAsync(ct)) return await ExistingOrRetryAsync(h.BusTripId, h.ScanId, ct);
        return Result<TripHandoverDto>.Success(await ToDtoAsync(h, ct));
    }

    private async Task<bool> TrySaveNewAsync(CancellationToken ct)
    {
        try { await _trips.SaveChangesAsync(ct); return true; }
        catch (ConcurrencyConflictException) { return false; }
    }

    /// <summary>The same scan id arrived twice at once: the one that was stored wins.</summary>
    private async Task<Result<TripHandoverDto>> ExistingOrRetryAsync(int tripId, string scanId, CancellationToken ct)
    {
        var stored = await _trips.GetHandoverByScanIdAsync(tripId, scanId, ct);
        return stored is null
            ? Result<TripHandoverDto>.Failure("The scan could not be saved. Try again.")
            : Result<TripHandoverDto>.Success(await ToDtoAsync(stored, ct));
    }

    private async Task NotifyAsync(TripHandover h, JourneyEvent e, CancellationToken ct)
    {
        var studentId = h.StudentId!.Value;
        var student = await _students.GetByIdAsync(studentId, ct);
        var links = await _students.GetLinkedGuardiansAsync(studentId, ct);
        var by = h.GuardianId is int gid ? links.FirstOrDefault(l => l.GuardianId == gid)?.Guardian?.FullName : null;
        var label = JourneyEventNames.Label(e.EventType);
        var title = $"{label} recorded";
        var message = $"{student?.FullName}: {label} recorded at {_clock.ToLocal(e.Timestamp):t}"
                      + (h.Stop is not null ? $" at {h.Stop.Name}" : "") + (by is not null ? $", verified with {by}." : ".");
        var guardianIds = links.Select(l => l.GuardianId).Distinct().ToList();
        foreach (var guardianId in guardianIds)
            await _notifications.AddAsync(new Notification
            {
                GuardianId = guardianId, StudentId = studentId, Type = NotificationType.Journey, Title = title, Message = message,
                RelatedEntityType = nameof(JourneyEvent), RelatedEntityId = e.JourneyEventId
            }, ct);
        await _notifications.SaveChangesAsync(ct);
        foreach (var guardianId in guardianIds)
            await _push.SendAsync(title, message, guardianId, ct);
    }

    private async Task<TripHandoverDto> ToDtoAsync(TripHandover h, CancellationToken ct)
    {
        // A card from another bus: the refusal is kept with the student for the audit, but the driver is not told who it is.
        var hidden = h.RejectCode == HandoverCodes.WrongBus;
        Student? student = h.StudentId is int sid && !hidden ? h.Student ?? await _students.GetByIdAsync(sid, ct) : null;
        var stop = h.Stop ?? (h.RouteStopId is int stopId ? await _trips.GetStopAsync(stopId, ct) : null);
        var links = h.StudentId is int id && !hidden ? await _students.GetLinkedGuardiansAsync(id, ct) : [];
        var guardian = h.GuardianId is int gid ? links.FirstOrDefault(l => l.GuardianId == gid) : null;
        var expected = h.State == HandoverState.AwaitingFace
            ? links.Where(l => l.IsAuthorizedForPickup && l.Guardian?.Status == RecordStatus.Active)
                .Select(l => new HandoverGuardianDto(l.GuardianId, l.Guardian.FullName, l.Relationship)).ToList()
            : [];
        var message = h.State switch
        {
            HandoverState.Authorized => h.EventType is JourneyEventType e ? $"{JourneyEventNames.Label(e)} recorded." : "Recorded.",
            HandoverState.AwaitingFace => "Card accepted. Verify the guardian's face to complete.",
            _ => h.RejectMessage
        };
        return new TripHandoverDto(h.TripHandoverId, h.BusTripId, h.State, h.EventType, h.RequiresGuardianFace,
            hidden ? null : h.StudentId, student?.FullName, student?.Grade, h.MaskedCardUid, h.RouteStopId, stop?.Name,
            h.RejectCode, message, h.GuardianId, guardian?.Guardian?.FullName, guardian?.Relationship, h.MatchScore,
            h.ReceivedAt, h.ClientRecordedAt, h.JourneyEvent?.Timestamp, h.ExpiresAt,
            Math.Max(0, _faceOptions.MaxLiveAttempts - h.FaceAttempts), expected, h.SubmittedOffline);
    }
}
