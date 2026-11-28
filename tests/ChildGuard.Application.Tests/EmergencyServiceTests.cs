using ChildGuard.Application.DTOs;
using ChildGuard.Application.Services;
using ChildGuard.Application.Tests.Fakes;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Tests;

public class EmergencyServiceTests
{
    private const int Driver = TripWorld.DriverId;
    private readonly TripWorld _w = new();
    private readonly FakeEmergencyRepository _repo = new();
    private readonly FakeLocationRepository _points = new();
    private readonly FakeStudentRepository _students = new();
    private readonly FakeNotificationRepository _notifications = new();
    private readonly FakePushNotificationSender _push = new();
    private readonly RecordingEmailSender _email = new();
    private readonly RecordingAuditTrail _audit = new();
    private readonly MutableTimeProvider _time;
    private readonly TripService _trips;
    private readonly EmergencyService _service;

    public EmergencyServiceTests()
    {
        var (clock, time) = TestClock.Create();
        _time = time;
        _w.Bus.Driver = new Driver { DriverId = Driver, FullName = "Ravi Kumar", Phone = "9800000007" };
        _repo.Admins.AddRange([("Office", "office@school.test"), ("Principal", "principal@school.test")]);
        _students.Students.AddRange([_w.Asha, _w.Ben]);
        foreach (var (g, s) in new[] { (1, _w.Asha), (2, _w.Ben) })
            _students.Links.Add(new StudentGuardian { StudentId = s.StudentId, GuardianId = g, Guardian = new Guardian { GuardianId = g, FullName = $"G{g}", Email = $"g{g}@x", PasswordHash = "x" } });
        _trips = new TripService(_w.Trips, _w.Schedule, clock);
        _service = new EmergencyService(_repo, _w.Trips, _points, _students, _notifications, _push, _email, clock, _audit);
    }

    private Task<Common.Result<EmergencyDto>> Report(EmergencyType type = EmergencyType.Medical, string id = "r-1", string? text = "Child fainted",
        double? lat = 21.17, double? lon = 72.83) =>
        _service.ReportAsync(Driver, new ReportEmergencyRequest(id, type, text, lat, lon, 12, _time.UtcNow, _time.UtcNow));

    [Fact]
    public async Task Report_DuringTrip_EmailsEveryAdmin_AndRecordsBusTripAndPosition()
    {
        var trip = (await _trips.StartAsync(Driver, new StartTripRequest(TripDirection.ToSchool))).Value!.TripId;
        var r = (await Report()).Value!;

        Assert.Equal(EmergencyStatus.Open, r.Status);
        Assert.Equal(_w.Bus.BusId, r.BusId);
        Assert.Equal(trip, r.TripId);
        Assert.Equal("Phone", r.LocationSource);
        Assert.Equal(2, r.AdminEmailsSent);
        Assert.Equal(2, _email.Sent.Count);
        Assert.All(_email.Sent, m => Assert.Contains("EMERGENCY", m.Subject));
        Assert.Contains("Ravi Kumar", _email.Sent[0].TextBody);
        Assert.Contains("9800000007", _email.Sent[0].TextBody);
        Assert.Contains("openstreetmap.org", _email.Sent[0].TextBody);
        Assert.Single(_audit.Entries, a => a.Action == "BusEmergencyReported");
    }

    [Fact]
    public async Task Report_NotifiesOnlyGuardiansOfStudentsOnTheBus()
    {
        var trip = (await _trips.StartAsync(Driver, new StartTripRequest(TripDirection.ToSchool))).Value!.TripId;
        _w.AddEvent(_w.Asha.StudentId, JourneyEventType.BusBoarding, _time.UtcNow, trip);
        var r = (await Report(EmergencyType.VehicleBreakdown, text: null)).Value!;

        Assert.Equal(1, r.GuardiansNotified);
        var n = Assert.Single(_notifications.Notifications);
        Assert.Equal(1, n.GuardianId);
        Assert.Equal(NotificationType.Transport, n.Type);
        Assert.Contains("school has been alerted", n.Message);
        Assert.Single(_push.Sent);
    }

    [Fact]
    public async Task Report_WithoutTrip_UsesTheDriversBus_AndNoGuardians()
    {
        var r = (await Report()).Value!;
        Assert.Equal(_w.Bus.BusId, r.BusId);
        Assert.Null(r.TripId);
        Assert.Equal(0, r.GuardiansNotified);
        Assert.Equal(2, r.AdminEmailsSent);
    }

    [Fact]
    public async Task Report_WithoutPhonePosition_UsesTheTripsLastGoodFix()
    {
        var trip = (await _trips.StartAsync(Driver, new StartTripRequest(TripDirection.ToSchool))).Value!.TripId;
        _points.Points.Add(new BusLocationPoint { BusTripId = trip, BusId = _w.Bus.BusId, RecordedAt = _time.UtcNow, Latitude = 21.2, Longitude = 72.9, Flag = LocationFlag.Ok });
        var r = (await Report(lat: null, lon: null)).Value!;
        Assert.Equal(21.2, r.Latitude);
        Assert.Equal("LastTripFix", r.LocationSource);
    }

    [Fact]
    public async Task Report_IsIdempotent()
    {
        var a = (await Report(id: "same")).Value!;
        var b = (await Report(id: "same")).Value!;
        Assert.Equal(a.EmergencyId, b.EmergencyId);
        Assert.Single(_repo.Items);
        Assert.Equal(2, _email.Sent.Count); // admins are not emailed twice
    }

    [Fact]
    public async Task Report_EmailFailuresAreCounted_NotHidden()
    {
        _email.FailFor.Add("principal@school.test");
        var r = (await Report()).Value!;
        Assert.Equal(1, r.AdminEmailsSent);
        Assert.Equal(1, r.AdminEmailsFailed);
    }

    [Fact]
    public async Task Report_Validation()
    {
        Assert.False((await Report(EmergencyType.Other, text: " ")).Succeeded); // "Other" needs words
        Assert.False((await Report(lat: 95)).Succeeded);
        Assert.False((await Report(lat: 21, lon: null)).Succeeded);
        Assert.False((await _service.ReportAsync(Driver, new ReportEmergencyRequest("x", (EmergencyType)99))).Succeeded);
        Assert.False((await _service.ReportAsync(Driver, new ReportEmergencyRequest("", EmergencyType.Medical))).Succeeded);
    }

    [Fact]
    public async Task Report_RefusedForADriverWithNoBus()
    {
        var r = await _service.ReportAsync(99, new ReportEmergencyRequest("x", EmergencyType.Medical));
        Assert.False(r.Succeeded);
        Assert.Contains("112", r.Error);
    }

    [Fact]
    public async Task Driver_SeesOnlyOwnReports()
    {
        var r = (await Report()).Value!;
        Assert.True((await _service.GetForDriverAsync(Driver, r.EmergencyId)).Succeeded);
        Assert.False((await _service.GetForDriverAsync(8, r.EmergencyId)).Succeeded);
    }

    [Fact]
    public async Task Lifecycle_AcknowledgeThenResolve_WithWhoAndWhy()
    {
        var r = (await Report()).Value!;
        var ack = (await _service.AcknowledgeAsync(r.EmergencyId, 5)).Value!;
        Assert.Equal(EmergencyStatus.Acknowledged, ack.Status);
        Assert.Equal(5, ack.AcknowledgedByAdminId);
        Assert.True((await _service.AcknowledgeAsync(r.EmergencyId, 6)).Succeeded); // idempotent
        Assert.Equal(5, _repo.Items.Single().AcknowledgedByAdminId);

        Assert.False((await _service.ResolveAsync(r.EmergencyId, 5, new ResolveEmergencyRequest("ok"))).Succeeded);
        var done = (await _service.ResolveAsync(r.EmergencyId, 5, new ResolveEmergencyRequest("Ambulance took the child to hospital; parents informed."))).Value!;
        Assert.Equal(EmergencyStatus.Resolved, done.Status);
        Assert.False((await _service.ResolveAsync(r.EmergencyId, 5, new ResolveEmergencyRequest("again and again"))).Succeeded);
        Assert.False((await _service.AcknowledgeAsync(r.EmergencyId, 5)).Succeeded);
        Assert.Contains(_audit.Entries, a => a.Action == "BusEmergencyResolved");
    }

    [Fact]
    public async Task Open_CanBeResolvedDirectly_AndListFiltersResolved()
    {
        var a = (await Report(id: "a")).Value!;
        await Report(id: "b");
        await _service.ResolveAsync(a.EmergencyId, 5, new ResolveEmergencyRequest("False alarm, confirmed with the driver by phone."));
        Assert.Single(await _service.ListAsync(unresolvedOnly: true));
        Assert.Equal(2, (await _service.ListAsync(unresolvedOnly: false)).Count);
    }
}
