using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Interfaces;
using ChildGuard.Application.Services;
using ChildGuard.Application.Tests.Fakes;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Tests;

/// <summary>
/// RFID + live guardian face handovers on a trip. The face layers run through the real VerificationSessionService
/// (with a fake face service), so these tests also prove the driver path keeps every existing face check.
/// </summary>
public class TripHandoverServiceTests
{
    private const int Driver = TripWorld.DriverId;
    private readonly TripWorld _w = new();
    private readonly MutableTimeProvider _time;
    private readonly FakeStudentRepository _students = new();
    private readonly FakeGuardianRepository _guardians = new();
    private readonly FakeVerificationRepository _verifications = new();
    private readonly FakeFaceServiceClient _faces = new();
    private readonly FakeFaceAuditLog _faceAudit = new();
    private readonly FakeNotificationRepository _notifications = new();
    private readonly FakePushNotificationSender _push = new();
    private readonly FaceVerificationOptions _faceOptions = new();
    private readonly TripService _tripService;
    private readonly TripHandoverService _service;

    public TripHandoverServiceTests()
    {
        var (clock, time) = TestClock.Create();
        _time = time;
        var references = new GuardianFaceReferenceService(_verifications, _guardians, _faces, new NullEmbeddingProtector(), _faceAudit, new BiometricsOptions(), time);
        // Desk setting off on purpose: a driver handover must still demand a live person.
        var sessions = new VerificationSessionService(_verifications, _students, references, _faces, _faceAudit, new FixedChallengeGenerator(),
            _faceOptions, new VerificationOptions { RequireLiveness = false }, time);
        _tripService = new TripService(_w.Trips, _w.Schedule, clock);
        _service = new TripHandoverService(_w.Trips, _w.Journey, _students, new JourneyValidationService(), sessions,
            _notifications, _push, clock, _faceOptions);

        _students.Students.AddRange([_w.Asha, _w.Ben]);
        // Guardian 1: Asha's mother (authorised). 2: Ben's father (authorised). 3: Asha's uncle (linked, NOT authorised).
        AddGuardian(1, "Priya", _w.Asha, authorised: true);
        AddGuardian(2, "Dev", _w.Ben, authorised: true);
        AddGuardian(3, "Uncle Raj", _w.Asha, authorised: false);
        _w.Trips.Cards.Add(new RfidCard { RfidCardId = 1, CardUid = "AA11", StudentId = _w.Asha.StudentId, Student = _w.Asha, Status = RfidCardStatus.Active });
        _w.Trips.Cards.Add(new RfidCard { RfidCardId = 2, CardUid = "BB22", StudentId = _w.Ben.StudentId, Student = _w.Ben, Status = RfidCardStatus.Active });
        _w.Trips.Cards.Add(new RfidCard { RfidCardId = 3, CardUid = "CC33", Status = RfidCardStatus.Active });
    }

    private void AddGuardian(int id, string name, Student student, bool authorised)
    {
        var g = _guardians.Guardians.FirstOrDefault(x => x.GuardianId == id);
        if (g is null)
        {
            g = new Guardian { GuardianId = id, FullName = name, Email = $"g{id}@x.test", PasswordHash = "x", Status = RecordStatus.Active };
            _guardians.Guardians.Add(g);
            _verifications.FaceData.Add(new GuardianFaceData { GuardianId = id, EmbeddingJson = $"[0.{id},0.5]", Model = "m", IsActive = true });
        }
        _students.Links.Add(new StudentGuardian { StudentId = student.StudentId, GuardianId = id, Guardian = g, Relationship = "Parent", IsAuthorizedForPickup = authorised });
    }

    /// <summary>The camera shows this guardian (every other candidate scores far below threshold).</summary>
    private void FaceIs(int guardianId) =>
        _faces.LivenessFactory = (steps, c) => FakeFaceServiceClient.PassingLiveness(steps, c, guardianId: guardianId);

    private int _scan;
    private Task<Result<TripHandoverDto>> Scan(int tripId, string uid, RouteStop stop, string? scanId = null, DateTime? at = null, bool offline = false) =>
        _service.ScanAsync(Driver, tripId, new TripScanRequest(uid, stop.RouteStopId, scanId ?? $"scan-{++_scan}", at, offline));

    private async Task<int> StartTrip(TripDirection direction = TripDirection.ToSchool) =>
        (await _tripService.StartAsync(Driver, new StartTripRequest(direction))).Value!.TripId;

    private async Task<Result<HandoverFaceResultDto>> Face(int handoverId, string prefix = "frame")
    {
        var challenge = (await _service.IssueChallengeAsync(Driver, handoverId)).Value!;
        _time.Advance(TimeSpan.FromSeconds(5));
        return await _service.LiveVerifyAsync(Driver, handoverId, new LiveVerifyRequest(challenge.ChallengeToken,
            Enumerable.Range(0, 10).Select(i => new LiveFrameDto($"{prefix}-{handoverId}-{_time.UtcNow.Ticks}-{i}", i * 400)).ToList()));
    }

    private async Task<TripHandoverDto> BoardAsha(int tripId)
    {
        var h = (await Scan(tripId, "AA11", _w.HomeA)).Value!;
        FaceIs(1);
        var r = await Face(h.HandoverId);
        Assert.True(r.Succeeded, r.Error);
        Assert.Equal(HandoverState.Authorized, r.Value!.Handover.State);
        return r.Value.Handover;
    }

    private static void Rejected(Result<TripHandoverDto> r, string code)
    {
        Assert.True(r.Succeeded, r.Error);
        Assert.Equal(HandoverState.Rejected, r.Value!.State);
        Assert.Equal(code, r.Value.RejectCode);
        Assert.False(string.IsNullOrWhiteSpace(r.Value.Message));
    }

    // ------------------------------------------------------------------ derivation table

    [Fact]
    public async Task HomePickup_RfidPasses_ButNothingRecordedUntilFace()
    {
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;

        Assert.Equal(HandoverState.AwaitingFace, h.State);
        Assert.Equal(JourneyEventType.BusBoarding, h.EventType);
        Assert.True(h.RequiresGuardianFace);
        Assert.Equal("Asha", h.StudentName);
        Assert.Contains(h.ExpectedGuardians, g => g.GuardianId == 1);
        Assert.DoesNotContain(h.ExpectedGuardians, g => g.GuardianId == 3);
        Assert.Empty(_w.Journey.Events);
        Assert.Empty(_notifications.Notifications);
    }

    [Fact]
    public async Task HomePickup_RfidAndAuthorisedLiveFace_RecordsBoardingAutomatically()
    {
        var trip = await StartTrip();
        var done = await BoardAsha(trip);

        var e = Assert.Single(_w.Journey.Events);
        Assert.Equal(JourneyEventType.BusBoarding, e.EventType);
        Assert.Equal(trip, e.BusTripId);
        Assert.Equal(EventSource.DriverApp, e.Source);
        Assert.Equal(1, e.RfidCardId);
        Assert.Equal(_w.Bus.BusId, e.BusId);
        Assert.Equal(1, done.GuardianId);
        Assert.Equal(e.JourneyEventId, _w.Trips.Handovers.Single().JourneyEventId);
        Assert.Empty(_verifications.Verifications); // no desk approval record is created
        Assert.Contains(_notifications.Notifications, n => n.GuardianId == 1 && n.StudentId == _w.Asha.StudentId);
    }

    [Fact]
    public async Task SchoolArrival_RfidOnly_AfterBoardingOnThisTrip()
    {
        var trip = await StartTrip();
        await BoardAsha(trip);
        var r = (await Scan(trip, "AA11", _w.School)).Value!;

        Assert.Equal(HandoverState.Authorized, r.State);
        Assert.Equal(JourneyEventType.SchoolArrival, r.EventType);
        Assert.False(r.RequiresGuardianFace);
        Assert.Equal(2, _w.Journey.Events.Count);
        Assert.Single(_w.Journey.AttendanceRecords, a => a.EventType == AttendanceEventType.SchoolArrival);
    }

    [Fact]
    public async Task SchoolArrival_RefusedWhenStudentDidNotBoardThisTrip()
    {
        var trip = await StartTrip();
        Rejected(await Scan(trip, "AA11", _w.School), HandoverCodes.NotOnBus);
        Assert.Empty(_w.Journey.Events);
    }

    [Fact]
    public async Task SchoolDeparture_RfidOnly_WhenAtSchool()
    {
        _w.AddEvent(_w.Asha.StudentId, JourneyEventType.SchoolArrival, _time.UtcNow.AddHours(-2));
        var trip = await StartTrip(TripDirection.FromSchool);
        var r = (await Scan(trip, "AA11", _w.School)).Value!;

        Assert.Equal(HandoverState.Authorized, r.State);
        Assert.Equal(JourneyEventType.SchoolDeparture, r.EventType);
        Assert.Single(_w.Journey.AttendanceRecords, a => a.EventType == AttendanceEventType.SchoolDeparture);
    }

    [Fact]
    public async Task SchoolDeparture_RefusedWhenNotAtSchool()
    {
        var trip = await StartTrip(TripDirection.FromSchool);
        Rejected(await Scan(trip, "AA11", _w.School), HandoverCodes.JourneyState);
    }

    [Fact]
    public async Task HomeDropoff_NeedsFace_AndBoardingOnThisTrip()
    {
        _w.AddEvent(_w.Asha.StudentId, JourneyEventType.SchoolArrival, _time.UtcNow.AddHours(-2));
        var trip = await StartTrip(TripDirection.FromSchool);
        Rejected(await Scan(trip, "AA11", _w.HomeA), HandoverCodes.NotOnBus);

        await Scan(trip, "AA11", _w.School);
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        Assert.Equal(HandoverState.AwaitingFace, h.State);
        Assert.Equal(JourneyEventType.BusDropoff, h.EventType);
        FaceIs(1);
        var r = (await Face(h.HandoverId)).Value!;
        Assert.Equal(HandoverState.Authorized, r.Handover.State);
        Assert.Equal(JourneyEventType.BusDropoff, _w.Journey.Events.Last().EventType);
        Assert.Equal(1, r.Handover.GuardianId);
    }

    // ------------------------------------------------------------------ RFID refusals

    [Fact]
    public async Task UnknownCard_Rejected() => Rejected(await Scan(await StartTrip(), "ZZ99", _w.HomeA), HandoverCodes.CardUnknown);

    [Fact]
    public async Task VeryLongUnknownUid_IsStoredMaskedWithinTheColumn()
    {
        var r = await Scan(await StartTrip(), new string('7', 96) + "ABCD", _w.HomeA);
        Rejected(r, HandoverCodes.CardUnknown);
        Assert.True(r.Value!.MaskedCardUid.Length <= 40);
        Assert.EndsWith("ABCD", r.Value.MaskedCardUid);
    }

    [Fact]
    public async Task UnassignedCard_Rejected() => Rejected(await Scan(await StartTrip(), "CC33", _w.HomeA), HandoverCodes.CardUnassigned);

    [Theory]
    [InlineData(RfidCardStatus.Inactive)]
    [InlineData(RfidCardStatus.Lost)]
    [InlineData(RfidCardStatus.Damaged)]
    [InlineData(RfidCardStatus.Retired)]
    public async Task RevokedCard_Rejected(RfidCardStatus status)
    {
        _w.Trips.Cards[0].Status = status;
        Rejected(await Scan(await StartTrip(), "AA11", _w.HomeA), HandoverCodes.CardRevoked);
    }

    [Fact]
    public async Task InactiveStudent_Rejected()
    {
        _w.Asha.Status = RecordStatus.Inactive;
        Rejected(await Scan(await StartTrip(), "AA11", _w.HomeA), HandoverCodes.StudentInactive);
    }

    [Fact]
    public async Task Scan_RejectsWrongBus()
    {
        var trip = await StartTrip();
        var otherBus = new Bus { BusId = 9, BusNumber = "B-09", Status = BusStatus.Active };
        _w.Journey.ActiveAssignments[_w.Asha.StudentId] = new StudentBusAssignment { StudentId = _w.Asha.StudentId, BusId = 9, Bus = otherBus, Status = RecordStatus.Active };
        var r = await Scan(trip, "AA11", _w.HomeA);
        Rejected(r, HandoverCodes.WrongBus);
        // A driver never learns who rides another bus.
        Assert.Null(r.Value!.StudentName);
        Assert.Null(r.Value.StudentId);
        Assert.Null(r.Value.Grade);
        Assert.DoesNotContain("Asha", r.Value.Message);
        Assert.Equal(_w.Asha.StudentId, _w.Trips.Handovers.Single().StudentId); // the audit still knows
    }

    [Fact]
    public async Task UnassignedStudent_RejectedAsWrongBus()
    {
        var trip = await StartTrip();
        _w.Journey.ActiveAssignments.Remove(_w.Asha.StudentId);
        Rejected(await Scan(trip, "AA11", _w.HomeA), HandoverCodes.WrongBus);
    }

    // ------------------------------------------------------------------ stop rules

    [Fact]
    public async Task HomePickup_AtAnotherStudentsStop_Rejected()
    {
        var r = await Scan(await StartTrip(), "AA11", _w.HomeB);
        Rejected(r, HandoverCodes.WrongStop);
        Assert.Contains("Oak Street", r.Value!.Message);
    }

    [Fact]
    public async Task HomePickup_WithNoAssignedStop_RejectedWithReason()
    {
        _w.Assign(_w.Asha, pickup: null, drop: _w.HomeA);
        var r = await Scan(await StartTrip(), "AA11", _w.HomeA);
        Rejected(r, HandoverCodes.StopNotAssigned);
        Assert.Equal(StopAssignmentRules.MissingPickup, r.Value!.Message);
    }

    [Fact]
    public async Task HomePickup_AtInactiveAssignedStop_Rejected()
    {
        _w.HomeA.Status = RecordStatus.Inactive;
        Rejected(await Scan(await StartTrip(), "AA11", _w.HomeA), HandoverCodes.StopInvalid);
    }

    [Fact]
    public async Task StopFromAnotherRoute_Rejected()
    {
        var foreign = new RouteStop { RouteStopId = 99, RouteId = 77, Name = "Elsewhere", Kind = RouteStopKind.School, Status = RecordStatus.Active };
        _w.Trips.Stops.Add(foreign);
        Rejected(await Scan(await StartTrip(), "AA11", foreign), HandoverCodes.StopInvalid);
    }

    [Fact]
    public async Task OnlyConfiguredSchoolStopsAreRfidOnly()
    {
        // A home stop never skips the face step, in either direction.
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        Assert.True(h.RequiresGuardianFace);
        Assert.Empty(_w.Journey.Events);
    }

    // ------------------------------------------------------------------ trip state, idempotency, offline

    [Fact]
    public async Task PausedTrip_RejectsEveryScan()
    {
        var trip = await StartTrip();
        await _tripService.PauseAsync(Driver, trip);
        Rejected(await Scan(trip, "AA11", _w.HomeA), HandoverCodes.TripNotActive);
    }

    [Fact]
    public async Task AnotherDriversTrip_IsNotFound()
    {
        var trip = await StartTrip();
        var r = await _service.ScanAsync(8, trip, new TripScanRequest("AA11", _w.HomeA.RouteStopId, "x"));
        Assert.False(r.Succeeded);
        Assert.Empty(_w.Trips.Handovers);
    }

    [Fact]
    public async Task Scan_SameScanIdReturnsOriginal()
    {
        var trip = await StartTrip();
        await BoardAsha(trip);
        var first = (await Scan(trip, "AA11", _w.School, scanId: "s-1")).Value!;
        var again = (await Scan(trip, "AA11", _w.School, scanId: "s-1")).Value!;

        Assert.Equal(first.HandoverId, again.HandoverId);
        Assert.Equal(2, _w.Journey.Events.Count);
        Assert.Single(_w.Journey.AttendanceRecords);
    }

    [Fact]
    public async Task SecondTapWhileAwaitingFace_ReturnsTheOpenHandover()
    {
        var trip = await StartTrip();
        var first = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        var second = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        Assert.Equal(first.HandoverId, second.HandoverId);
    }

    [Fact]
    public async Task BoardingTwice_RejectedAsAlreadyRecorded()
    {
        var trip = await StartTrip();
        await BoardAsha(trip);
        Rejected(await Scan(trip, "AA11", _w.HomeA), HandoverCodes.AlreadyRecorded);
        Assert.Single(_w.Journey.Events);
    }

    [Fact]
    public async Task OfflineHomeScan_NeverAuthorised()
    {
        var trip = await StartTrip();
        Rejected(await Scan(trip, "AA11", _w.HomeA, at: _time.UtcNow, offline: true), HandoverCodes.OfflineNotAllowed);
        Assert.Empty(_verifications.Sessions);
    }

    [Fact]
    public async Task OfflineSchoolScan_KeepsDeviceTime_AndReceivedTime()
    {
        var trip = await StartTrip();
        await BoardAsha(trip);
        var captured = _time.UtcNow.AddSeconds(30);
        _time.Advance(TimeSpan.FromMinutes(20)); // the phone was offline for a while
        var r = (await Scan(trip, "AA11", _w.School, at: captured, offline: true)).Value!;

        Assert.Equal(HandoverState.Authorized, r.State);
        Assert.True(r.SubmittedOffline);
        Assert.Equal(captured, r.EventTime);
        Assert.Equal(_time.UtcNow, r.ReceivedAt);
        Assert.Equal(captured, _w.Journey.Events.Last().Timestamp);
        Assert.Equal(captured, _w.Journey.AttendanceRecords.Single().RecordedAtUtc);
    }

    [Fact]
    public async Task OfflineScan_WithImplausibleDeviceTime_Rejected()
    {
        var trip = await StartTrip();
        await BoardAsha(trip);
        Rejected(await Scan(trip, "AA11", _w.School, at: _time.UtcNow.AddHours(3), offline: true), HandoverCodes.ClockInvalid);
        Rejected(await Scan(trip, "AA11", _w.School, at: _time.UtcNow.AddHours(-5), offline: true), HandoverCodes.ClockInvalid);
        Rejected(await Scan(trip, "AA11", _w.School, at: null, offline: true), HandoverCodes.ClockInvalid);
    }

    // ------------------------------------------------------------------ face refusals

    [Fact]
    public async Task Face_UnknownFaceRejected_NothingRecorded()
    {
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        FaceIs(42); // nobody linked to Asha
        var r = (await Face(h.HandoverId)).Value!;

        Assert.False(r.Face!.Verified);
        Assert.Equal(HandoverState.AwaitingFace, r.Handover.State); // can retry
        Assert.Empty(_w.Journey.Events);
    }

    [Fact]
    public async Task Face_UnauthorisedGuardianRejected()
    {
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        FaceIs(3);
        var r = (await Face(h.HandoverId)).Value!;
        Assert.Equal(AuthorisationResult.Unauthorised, r.Face!.Authorisation);
        Assert.Empty(_w.Journey.Events);
    }

    [Fact]
    public async Task Face_ArchivedGuardianRejected()
    {
        AddGuardian(2, "Dev", _w.Asha, authorised: true); // keeps the handover possible
        _guardians.Guardians.Single(g => g.GuardianId == 1).Status = RecordStatus.Inactive;
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        Assert.DoesNotContain(h.ExpectedGuardians, g => g.GuardianId == 1);
        FaceIs(1);
        var r = (await Face(h.HandoverId)).Value!;
        Assert.False(r.Face!.Verified);
        Assert.Empty(_w.Journey.Events);
    }

    [Fact]
    public async Task OnlyGuardianArchived_RejectedAtScan()
    {
        _guardians.Guardians.Single(g => g.GuardianId == 1).Status = RecordStatus.Inactive;
        Rejected(await Scan(await StartTrip(), "AA11", _w.HomeA), HandoverCodes.NoGuardianFace);
    }

    [Fact]
    public async Task Face_GuardianOfAnotherChildCannotCollect()
    {
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        FaceIs(2); // Ben's father, not linked to Asha
        var r = (await Face(h.HandoverId)).Value!;
        Assert.False(r.Face!.Verified);
        Assert.Empty(_w.Journey.Events);
    }

    [Fact]
    public async Task Face_GuardianLinkedToTwoChildren_WorksForEach()
    {
        AddGuardian(1, "Priya", _w.Ben, authorised: true);
        var trip = await StartTrip();
        await BoardAsha(trip);
        var h = (await Scan(trip, "BB22", _w.HomeB)).Value!;
        FaceIs(1);
        Assert.Equal(HandoverState.Authorized, (await Face(h.HandoverId)).Value!.Handover.State);
    }

    [Fact]
    public async Task Face_EitherOfTwoAuthorisedGuardiansMayHandOver()
    {
        AddGuardian(2, "Dev", _w.Asha, authorised: true);
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        FaceIs(2);
        Assert.Equal(2, (await Face(h.HandoverId)).Value!.Handover.GuardianId);
    }

    [Fact]
    public async Task Face_LivenessFailureBlocks_EvenWhenDeskLivenessIsOff()
    {
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        _faces.LivenessFactory = (steps, c) => FakeFaceServiceClient.PassingLiveness(steps, c, guardianId: 1) with
        {
            Passive = new PassiveSignals(true, 5, [0.1, 0.1, 0.1, 0.1, 0.1], 0.0, 0.1, 0.1)
        };
        var r = (await Face(h.HandoverId)).Value!;
        Assert.Equal(LivenessResult.Fail, r.Face!.Liveness);
        Assert.Empty(_w.Journey.Events);
    }

    [Fact]
    public async Task Face_ReplayedCaptureRejected()
    {
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        FaceIs(42);
        var c1 = (await _service.IssueChallengeAsync(Driver, h.HandoverId)).Value!;
        _time.Advance(TimeSpan.FromSeconds(5));
        var frames = Enumerable.Range(0, 10).Select(i => new LiveFrameDto($"same-{i}", i * 400)).ToList();
        await _service.LiveVerifyAsync(Driver, h.HandoverId, new LiveVerifyRequest(c1.ChallengeToken, frames));

        // The same burst again (now showing the right face) cannot be reused, and the old token is spent.
        FaceIs(1);
        Assert.False((await _service.LiveVerifyAsync(Driver, h.HandoverId, new LiveVerifyRequest(c1.ChallengeToken, frames))).Succeeded);
        var c2 = (await _service.IssueChallengeAsync(Driver, h.HandoverId)).Value!;
        _time.Advance(TimeSpan.FromSeconds(5));
        var replay = (await _service.LiveVerifyAsync(Driver, h.HandoverId, new LiveVerifyRequest(c2.ChallengeToken, frames))).Value!;
        Assert.False(replay.Face!.Verified);
        Assert.Empty(_w.Journey.Events);
    }

    [Fact]
    public async Task Face_PoorImageQuality_AsksForRetake()
    {
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        _faces.LivenessFactory = (steps, c) => FakeFaceServiceClient.PassingLiveness(steps, c, guardianId: 1) with { NeutralQuality = null };
        var r = (await Face(h.HandoverId)).Value!;
        Assert.Equal(CheckResult.Fail, r.Face!.Quality);
        Assert.Equal(HandoverState.AwaitingFace, r.Handover.State);
    }

    [Fact]
    public async Task Face_AttemptsExhausted_RejectsHandover()
    {
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        FaceIs(42);
        TripHandoverDto last = h;
        for (var i = 0; i < _faceOptions.MaxLiveAttempts; i++)
            last = (await Face(h.HandoverId, $"try{i}")).Value!.Handover;

        Assert.Equal(HandoverState.Rejected, last.State);
        Assert.Equal(HandoverCodes.FaceFailed, last.RejectCode);
        Assert.False((await _service.IssueChallengeAsync(Driver, h.HandoverId)).Succeeded);
    }

    [Fact]
    public async Task Face_StepExpires()
    {
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        _time.Advance(_faceOptions.SessionLifetime + TimeSpan.FromMinutes(1));
        Assert.False((await _service.IssueChallengeAsync(Driver, h.HandoverId)).Succeeded);
        Assert.Equal(HandoverState.Expired, _w.Trips.Handovers.Single().State);
    }

    [Fact]
    public async Task Face_OtherDriverCannotUseTheHandover()
    {
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        Assert.False((await _service.IssueChallengeAsync(8, h.HandoverId)).Succeeded);
    }

    [Fact]
    public async Task NoGuardianWithAFace_RejectedAtScan()
    {
        _verifications.FaceData.RemoveAll(f => f.GuardianId == 1);
        Rejected(await Scan(await StartTrip(), "AA11", _w.HomeA), HandoverCodes.NoGuardianFace);
    }

    // ------------------------------------------------------------------ final commit re-checks

    [Fact]
    public async Task FinalCommit_RefusesWhenCardRevokedMeanwhile()
    {
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        _w.Trips.Cards[0].Status = RfidCardStatus.Lost;
        FaceIs(1);
        var r = (await Face(h.HandoverId)).Value!;
        Assert.Equal(HandoverState.Rejected, r.Handover.State);
        Assert.Equal(HandoverCodes.CardRevoked, r.Handover.RejectCode);
        Assert.Empty(_w.Journey.Events);
    }

    [Fact]
    public async Task FinalCommit_RefusesWhenTripPaused()
    {
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        var challenge = (await _service.IssueChallengeAsync(Driver, h.HandoverId)).Value!;
        await _tripService.PauseAsync(Driver, trip);
        _time.Advance(TimeSpan.FromSeconds(5));
        FaceIs(1);
        var r = await _service.LiveVerifyAsync(Driver, h.HandoverId, new LiveVerifyRequest(challenge.ChallengeToken,
            Enumerable.Range(0, 10).Select(i => new LiveFrameDto($"p-{i}", i * 400)).ToList()));
        Assert.False(r.Succeeded && r.Value!.Handover.State == HandoverState.Authorized);
        Assert.Empty(_w.Journey.Events);
    }

    [Fact]
    public async Task FinalCommit_RefusesWhenStudentMovedToAnotherBus()
    {
        var trip = await StartTrip();
        var h = (await Scan(trip, "AA11", _w.HomeA)).Value!;
        _w.Journey.ActiveAssignments[_w.Asha.StudentId] = new StudentBusAssignment { StudentId = _w.Asha.StudentId, BusId = 9, Status = RecordStatus.Active };
        FaceIs(1);
        var r = (await Face(h.HandoverId)).Value!;
        Assert.Equal(HandoverCodes.WrongBus, r.Handover.RejectCode);
        Assert.Empty(_w.Journey.Events);
    }

    [Fact]
    public async Task EveryAttemptIsKept()
    {
        var trip = await StartTrip();
        await Scan(trip, "ZZ99", _w.HomeA);
        await Scan(trip, "AA11", _w.HomeB);
        await BoardAsha(trip);
        var list = await _service.ListAsync(Driver, trip);
        Assert.Equal(3, list.Value!.Count);
    }
}
