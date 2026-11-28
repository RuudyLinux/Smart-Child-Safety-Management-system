using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ChildGuard.Api.IntegrationTests.Infrastructure;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Services;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ChildGuard.Api.IntegrationTests;

/// <summary>The production default: bus checkpoints only through the driver app.</summary>
public sealed class DriverVerificationFactory : ApiFactory
{
    protected override IDictionary<string, string> Settings
    {
        get
        {
            var settings = base.Settings;
            settings["Transport__RequireDriverVerification"] = "true";
            return settings;
        }
    }
}

/// <summary>
/// Driver app end to end against the real API and database (face service faked): device-bound sign-in, trips,
/// RFID + live guardian face at home stops, RFID-only at the school stop, and the backend authorization matrix.
/// </summary>
public class DriverTripApiTests : IClassFixture<DriverVerificationFactory>
{
    private readonly DriverVerificationFactory _api;
    public DriverTripApiTests(DriverVerificationFactory api) => _api = api;

    private sealed record World(int DriverId, string EmployeeCode, int BusId, int HomeStopId, int SchoolStopId, Child Child);

    private static int _n;

    /// <summary>A driver on an active bus whose route has one home stop and one school stop; one child assigned to that home stop.</summary>
    private async Task<World> ArrangeAsync(bool assignStops = true)
    {
        var n = Interlocked.Increment(ref _n);
        var child = await _api.NewChildAsync();
        await using var db = _api.NewDb();
        var driver = new Driver { FullName = $"Driver {n}", EmployeeCode = $"DRV-{n}-{Guid.NewGuid():N}"[..20], Status = RecordStatus.Active };
        var route = new Route { RouteName = $"Route {n} {Guid.NewGuid():N}"[..30], Status = RecordStatus.Active };
        var home = new RouteStop { Route = route, Sequence = 1, Name = $"Home stop {n}", Kind = RouteStopKind.Regular };
        var school = new RouteStop { Route = route, Sequence = 2, Name = "School gate", Kind = RouteStopKind.School };
        var bus = new Bus { BusNumber = $"IT-{n}-{Guid.NewGuid():N}"[..20], Capacity = 30, Driver = driver, Route = route, Status = BusStatus.Active };
        db.AddRange(driver, route, home, school, bus);
        await db.SaveChangesAsync();
        db.Add(new StudentBusAssignment
        {
            StudentId = child.StudentId, BusId = bus.BusId, RouteId = route.RouteId,
            PickupStopId = assignStops ? home.RouteStopId : null, DropStopId = assignStops ? home.RouteStopId : null, Status = RecordStatus.Active
        });
        await db.SaveChangesAsync();
        return new World(driver.DriverId, driver.EmployeeCode!, bus.BusId, home.RouteStopId, school.RouteStopId, child);
    }

    private async Task<(HttpClient Client, DriverAuthResultDto Auth)> SignInDriverAsync(World w)
    {
        var admin = await _api.AdminClientAsync();
        var code = await admin.PostAsync($"/api/transport-ops/drivers/{w.DriverId}/activation-code", null);
        code.EnsureSuccessStatusCode();
        var activation = (await code.Content.ReadFromJsonAsync<DriverActivationCodeDto>(Json.Options))!;

        var anon = _api.CreateClient();
        var activated = await anon.PostAsJsonAsync("/api/driver/auth/activate",
            new DriverActivateRequest(w.EmployeeCode, activation.Code, "Driver123", "Test phone"), Json.Options);
        activated.EnsureSuccessStatusCode();
        var auth = (await activated.Content.ReadFromJsonAsync<DriverAuthResultDto>(Json.Options))!;
        var client = _api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return (client, auth);
    }

    private static async Task<T> Read<T>(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return (await r.Content.ReadFromJsonAsync<T>(Json.Options))!;
    }

    private static Task<HttpResponseMessage> ScanAsync(HttpClient driver, int tripId, string uid, int stopId, string? scanId = null) =>
        driver.PostAsJsonAsync($"/api/driver/trips/{tripId}/scans", new TripScanRequest(uid, stopId, scanId ?? Guid.NewGuid().ToString("N")), Json.Options);

    private async Task<HandoverFaceResultDto> FaceAsync(HttpClient driver, int handoverId)
    {
        var challenge = await Read<LiveChallengeDto>(await driver.PostAsync($"/api/driver/handovers/{handoverId}/challenge", null));
        _api.Time.Advance(TimeSpan.FromSeconds(5));
        var frames = Enumerable.Range(0, 10).Select(i => new LiveFrameDto($"drv-{handoverId}-{Guid.NewGuid():N}-{i}", i * 400)).ToList();
        return await Read<HandoverFaceResultDto>(await driver.PostAsJsonAsync($"/api/driver/handovers/{handoverId}/live-verify",
            new LiveVerifyRequest(challenge.ChallengeToken, frames), Json.Options));
    }

    private void ResetFace()
    {
        _api.Face.NextAnalysis = Application.Common.Result<Application.Interfaces.ImageAnalysis>.Success(FakeFaceServiceClient.Clean);
        _api.Face.ScoreByGuardian.Clear();
        _api.Face.NextLivenessFailure = null;
        _api.Face.LivenessFactory = null;
    }

    [Fact]
    public async Task MorningTrip_HomeHandoverWithFace_ThenSchoolArrivalRfidOnly_EndsClean()
    {
        ResetFace();
        var w = await ArrangeAsync();
        var (driver, _) = await SignInDriverAsync(w);

        var home = await Read<DriverHomeDto>(await driver.GetAsync("/api/driver/me"));
        Assert.Equal(w.BusId, Assert.Single(home.Buses).BusId);

        var trip = await Read<TripDto>(await driver.PostAsJsonAsync("/api/driver/trips", new StartTripRequest(TripDirection.ToSchool), Json.Options));
        Assert.Equal(TripState.Active, trip.State);

        var awaiting = await Read<TripHandoverDto>(await ScanAsync(driver, trip.TripId, w.Child.CardUid, w.HomeStopId));
        Assert.True(awaiting.State == HandoverState.AwaitingFace, $"{awaiting.State} {awaiting.RejectCode}: {awaiting.Message}");
        Assert.Equal(JourneyEventType.BusBoarding, awaiting.EventType);

        await using (var db = _api.NewDb())
            Assert.False(await db.JourneyEvents.AnyAsync(e => e.StudentId == w.Child.StudentId)); // nothing before the face step

        var boarded = await FaceAsync(driver, awaiting.HandoverId);
        Assert.True(boarded.Face!.Verified);
        Assert.Equal(HandoverState.Authorized, boarded.Handover.State);
        Assert.Equal(w.Child.GuardianId, boarded.Handover.GuardianId);

        var arrived = await Read<TripHandoverDto>(await ScanAsync(driver, trip.TripId, w.Child.CardUid, w.SchoolStopId));
        Assert.Equal(HandoverState.Authorized, arrived.State);
        Assert.Equal(JourneyEventType.SchoolArrival, arrived.EventType);

        var ended = await Read<TripDto>(await driver.PostAsync($"/api/driver/trips/{trip.TripId}/end", null));
        Assert.Equal(0, ended.OnboardAtEnd);

        await using var check = _api.NewDb();
        var events = await check.JourneyEvents.Where(e => e.StudentId == w.Child.StudentId).OrderBy(e => e.Timestamp).ToListAsync();
        Assert.Equal([JourneyEventType.BusBoarding, JourneyEventType.SchoolArrival], events.Select(e => e.EventType));
        Assert.All(events, e => { Assert.Equal(trip.TripId, e.BusTripId); Assert.Equal(EventSource.DriverApp, e.Source); });
        Assert.True(await check.AttendanceRecords.AnyAsync(a => a.StudentId == w.Child.StudentId && a.EventType == AttendanceEventType.SchoolArrival));
        Assert.True(await check.Notifications.AnyAsync(n => n.GuardianId == w.Child.GuardianId && n.RelatedEntityId == events[0].JourneyEventId));
        Assert.False(await check.GuardianVerifications.AnyAsync(v => v.StudentId == w.Child.StudentId)); // no desk approval involved
    }

    [Fact]
    public async Task EndingWithStudentOnBoard_FlagsDiscrepancy_AdminResolves()
    {
        ResetFace();
        var w = await ArrangeAsync();
        var (driver, _) = await SignInDriverAsync(w);
        var trip = await Read<TripDto>(await driver.PostAsJsonAsync("/api/driver/trips", new StartTripRequest(TripDirection.ToSchool), Json.Options));
        var h = await Read<TripHandoverDto>(await ScanAsync(driver, trip.TripId, w.Child.CardUid, w.HomeStopId));
        await FaceAsync(driver, h.HandoverId);

        var ended = await Read<TripDto>(await driver.PostAsync($"/api/driver/trips/{trip.TripId}/end", null));
        var d = Assert.Single(ended.Discrepancies);

        var admin = await _api.AdminClientAsync();
        var open = await Read<List<TripDiscrepancyDto>>(await admin.GetAsync("/api/transport-ops/discrepancies"));
        Assert.Contains(open, x => x.DiscrepancyId == d.DiscrepancyId);
        var resolve = await admin.PostAsJsonAsync($"/api/transport-ops/discrepancies/{d.DiscrepancyId}/resolve",
            new ResolveDiscrepancyRequest("Child found at school office; confirmed by class teacher."), Json.Options);
        Assert.Equal(HttpStatusCode.NoContent, resolve.StatusCode);

        await using var db = _api.NewDb();
        Assert.False(await db.JourneyEvents.AnyAsync(e => e.StudentId == w.Child.StudentId && e.EventType == JourneyEventType.SchoolArrival));
    }

    [Fact]
    public async Task UnassignedStops_AreRefusedWithReason_AndListedForAdmins()
    {
        ResetFace();
        var w = await ArrangeAsync(assignStops: false);
        var (driver, _) = await SignInDriverAsync(w);
        var trip = await Read<TripDto>(await driver.PostAsJsonAsync("/api/driver/trips", new StartTripRequest(TripDirection.ToSchool), Json.Options));

        var r = await Read<TripHandoverDto>(await ScanAsync(driver, trip.TripId, w.Child.CardUid, w.HomeStopId));
        Assert.Equal(HandoverState.Rejected, r.State);
        Assert.Equal(HandoverCodes.StopNotAssigned, r.RejectCode);
        Assert.Equal(StopAssignmentRules.MissingPickup, r.Message);

        var admin = await _api.AdminClientAsync();
        var issues = await Read<List<StopIssueDto>>(await admin.GetAsync("/api/transport-ops/stop-issues"));
        Assert.Contains(issues, i => i.StudentId == w.Child.StudentId && i.PickupIssue == StopAssignmentRules.MissingPickup);
        await driver.PostAsync($"/api/driver/trips/{trip.TripId}/end", null);
    }

    [Fact]
    public async Task FixedScanner_CannotRecordBusCheckpoints_ButGateScansStillWork()
    {
        var child = await _api.NewChildAsync();
        var admin = await _api.AdminClientAsync();

        var bus = await admin.ScanOkAsync(child, JourneyEventType.BusBoarding);
        Assert.False(bus.EventRecorded);
        Assert.Equal(RfidService.BusCheckpointNeedsDriverApp, bus.Message);

        Assert.True((await admin.ScanOkAsync(child, JourneyEventType.SchoolArrival)).EventRecorded);
        await using var db = _api.NewDb();
        Assert.True(await db.AuditEntries.AnyAsync(a => a.Action == "RfidBusScanBlocked" && a.StudentId == child.StudentId));
        Assert.False(await db.JourneyEvents.AnyAsync(e => e.StudentId == child.StudentId && e.EventType == JourneyEventType.BusBoarding));
    }

    [Fact]
    public async Task AuthorizationMatrix()
    {
        var w = await ArrangeAsync();
        var (driver, auth) = await SignInDriverAsync(w);
        var admin = await _api.AdminClientAsync();
        var anon = _api.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/driver/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/driver/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await driver.GetAsync("/api/transport-ops/trips")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await driver.PostAsJsonAsync("/api/rfid/scan",
            new RfidScanRequest(w.Child.CardUid, w.Child.DeviceId, JourneyEventType.SchoolArrival), Json.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await driver.GetAsync("/api/verification/history")).StatusCode);

        // Another driver's trip is not found.
        var other = await ArrangeAsync();
        var (otherDriver, _) = await SignInDriverAsync(other);
        var trip = await Read<TripDto>(await driver.PostAsJsonAsync("/api/driver/trips", new StartTripRequest(TripDirection.ToSchool), Json.Options));
        Assert.Equal(HttpStatusCode.NotFound, (await otherDriver.PostAsync($"/api/driver/trips/{trip.TripId}/pause", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ScanAsync(otherDriver, trip.TripId, w.Child.CardUid, w.HomeStopId)).StatusCode);
        // One open trip per driver.
        Assert.Equal(HttpStatusCode.BadRequest, (await driver.PostAsJsonAsync("/api/driver/trips", new StartTripRequest(TripDirection.FromSchool), Json.Options)).StatusCode);
        await driver.PostAsync($"/api/driver/trips/{trip.TripId}/end", null);

        // A revoked device loses access at once, and so does a driver whose sign-in is disabled.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/transport-ops/drivers/{w.DriverId}/devices/{auth.DeviceId}/revoke", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await driver.GetAsync("/api/driver/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/driver/auth/login",
            new DriverLoginRequest(w.EmployeeCode, "Driver123", auth.DeviceSecret!), Json.Options)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await otherDriver.GetAsync("/api/driver/me")).StatusCode);
        await admin.PostAsJsonAsync($"/api/transport-ops/drivers/{other.DriverId}/login", new { enabled = false }, Json.Options);
        Assert.Equal(HttpStatusCode.Unauthorized, (await otherDriver.GetAsync("/api/driver/me")).StatusCode);
    }

    [Fact]
    public async Task Gps_FixesAreStoredChecked_AndVisibleToAdmins()
    {
        var w = await ArrangeAsync();
        var (driver, _) = await SignInDriverAsync(w);
        var trip = await Read<TripDto>(await driver.PostAsJsonAsync("/api/driver/trips", new StartTripRequest(TripDirection.ToSchool), Json.Options));
        _api.Time.Advance(TimeSpan.FromMinutes(1));
        var now = _api.Time.GetUtcNow().UtcDateTime;
        var batch = new LocationBatchRequest([
            new(now.AddSeconds(-20), 21.1702, 72.8311, 8, 6, 90),
            new(now.AddSeconds(-10), 21.1707, 72.8311, 8, 6, 90),
            new(now.AddSeconds(-5), 21.4000, 72.8311, 8, 6, 90),   // about 25 km in 5 s: suspicious
            new(now, 21.1712, 72.8311, 300, 6, 90),               // low accuracy
            new(now.AddMinutes(10), 21.17, 72.83, 8, 6, 90),       // future: refused
        ]);

        var r = await Read<LocationBatchResultDto>(await driver.PostAsJsonAsync($"/api/driver/trips/{trip.TripId}/locations", batch, Json.Options));
        Assert.Equal(4, r.Accepted);
        Assert.Equal(2, r.Flagged);
        Assert.Equal(4, Assert.Single(r.Refused).Index);
        Assert.Equal(TripGpsStatus.Live, r.Location.Status);
        Assert.Equal(21.1707, r.Location.Last!.Latitude, 4);

        // A resend changes nothing.
        var again = await Read<LocationBatchResultDto>(await driver.PostAsJsonAsync($"/api/driver/trips/{trip.TripId}/locations", batch, Json.Options));
        Assert.Equal(0, again.Accepted);
        Assert.Equal(4, again.Duplicates);

        var admin = await _api.AdminClientAsync();
        var seen = await Read<TripLocationDto>(await admin.GetAsync($"/api/transport-ops/trips/{trip.TripId}/location"));
        Assert.Equal(4, seen.TotalPoints);
        Assert.Equal(1, seen.SuspiciousPoints);
        Assert.Equal(1, seen.LowAccuracyPoints);

        var fleet = await Read<FleetDashboardDto>(await admin.GetAsync("/api/transport-ops/fleet"));
        var row = fleet.Buses.Single(b => b.BusId == w.BusId);
        Assert.Equal(trip.TripId, row.Trip!.TripId);
        Assert.Equal(TripGpsStatus.Live, row.Gps!.Status);
        Assert.Equal(21.1707, row.Gps.Latitude!.Value, 4);
        Assert.Equal(1, row.Gps.SuspiciousPoints);
        Assert.Equal(HttpStatusCode.Forbidden, (await driver.GetAsync("/api/transport-ops/fleet")).StatusCode);

        _api.Time.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(TripGpsStatus.Stale, (await Read<TripLocationDto>(await driver.GetAsync($"/api/driver/trips/{trip.TripId}/location"))).Status);

        // Not another driver's trip, not after the trip ended, never anonymously or as admin.
        var other = await ArrangeAsync();
        var (otherDriver, _) = await SignInDriverAsync(other);
        Assert.Equal(HttpStatusCode.NotFound, (await otherDriver.PostAsJsonAsync($"/api/driver/trips/{trip.TripId}/locations", batch, Json.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync($"/api/driver/trips/{trip.TripId}/locations", batch, Json.Options)).StatusCode);
        await driver.PostAsync($"/api/driver/trips/{trip.TripId}/end", null);
        Assert.Equal(HttpStatusCode.BadRequest, (await driver.PostAsJsonAsync($"/api/driver/trips/{trip.TripId}/locations",
            new LocationBatchRequest([new(_api.Time.GetUtcNow().UtcDateTime, 21.17, 72.83, 8)]), Json.Options)).StatusCode);
    }

    [Fact]
    public async Task StopCoordinates_RoundTrip_BothOrNeither()
    {
        var w = await ArrangeAsync();
        var admin = await _api.AdminClientAsync();
        int routeId;
        await using (var db = _api.NewDb()) routeId = (await db.RouteStops.FirstAsync(s => s.RouteStopId == w.HomeStopId)).RouteId;

        var ok = await admin.PutAsJsonAsync($"/api/transportation/routes/{routeId}/stops/{w.HomeStopId}",
            new RouteStopRequest("Home stop", null, null, null, RouteStopKind.Regular, 21.1702, 72.8311), Json.Options);
        Assert.True(ok.IsSuccessStatusCode, await ok.Content.ReadAsStringAsync());
        var half = await admin.PutAsJsonAsync($"/api/transportation/routes/{routeId}/stops/{w.HomeStopId}",
            new RouteStopRequest("Home stop", null, null, null, RouteStopKind.Regular, 21.1702, null), Json.Options);
        Assert.Equal(HttpStatusCode.BadRequest, half.StatusCode);

        await using var check = _api.NewDb();
        var stop = await check.RouteStops.SingleAsync(s => s.RouteStopId == w.HomeStopId);
        Assert.Equal(21.1702, stop.Latitude!.Value, 4);
        Assert.Equal(72.8311, stop.Longitude!.Value, 4);
    }

    [Fact]
    public async Task ParentLiveTracking_OwnChildOnly_WithTripAndApproachNotifications()
    {
        var w = await ArrangeAsync();
        await using (var db = _api.NewDb())
        {
            var home = await db.RouteStops.SingleAsync(s => s.RouteStopId == w.HomeStopId);
            (home.Latitude, home.Longitude) = (21.1702, 72.8311);
            await db.SaveChangesAsync();
        }
        var (driver, _) = await SignInDriverAsync(w);
        var parent = _api.GuardianClient(w.Child.GuardianId);
        var otherParent = _api.GuardianClient((await _api.NewChildAsync(withFace: false)).GuardianId);

        var before = await Read<BusLiveDto>(await parent.GetAsync($"/api/me/students/{w.Child.StudentId}/bus-live"));
        Assert.True(before.HasBus);
        Assert.Null(before.Gps);
        Assert.True(before.Stops.Single(s => s.StopId == w.HomeStopId).IsPickup);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherParent.GetAsync($"/api/me/students/{w.Child.StudentId}/bus-live")).StatusCode);

        var trip = await Read<TripDto>(await driver.PostAsJsonAsync("/api/driver/trips", new StartTripRequest(TripDirection.ToSchool), Json.Options));
        _api.Time.Advance(TimeSpan.FromMinutes(2));
        var now = _api.Time.GetUtcNow().UtcDateTime;
        await Read<LocationBatchResultDto>(await driver.PostAsJsonAsync($"/api/driver/trips/{trip.TripId}/locations", new LocationBatchRequest([
            new(now.AddSeconds(-60), 21.1882, 72.8311, 8, 10, 180),
            new(now.AddSeconds(-30), 21.1790, 72.8311, 8, 10, 180),
            new(now, 21.1730, 72.8311, 8, 10, 180),   // about 300 m from the pickup stop
        ]), Json.Options));

        var live = await Read<BusLiveDto>(await parent.GetAsync($"/api/me/students/{w.Child.StudentId}/bus-live"));
        Assert.Equal(TripGpsStatus.Live, live.Gps!.Status);
        Assert.Equal(21.1730, live.Gps.Latitude!.Value, 4);
        Assert.Equal(ParentStudentStatus.WaitingForBus, live.StudentStatus);
        Assert.NotNull(live.Eta);

        await using var check = _api.NewDb();
        var notes = await check.Notifications.Where(n => n.GuardianId == w.Child.GuardianId && n.Type == NotificationType.Transport).ToListAsync();
        Assert.Contains(notes, n => n.Title.Contains("trip started"));
        Assert.Single(notes, n => n.Title.Contains("approaching"));
        await driver.PostAsync($"/api/driver/trips/{trip.TripId}/end", null);
    }

    [Fact]
    public async Task Emergency_ReportedOnce_GuardiansOnBoardTold_AdminAcknowledgesAndResolves()
    {
        ResetFace();
        var w = await ArrangeAsync();
        var (driver, _) = await SignInDriverAsync(w);
        var trip = await Read<TripDto>(await driver.PostAsJsonAsync("/api/driver/trips", new StartTripRequest(TripDirection.ToSchool), Json.Options));
        var h = await Read<TripHandoverDto>(await ScanAsync(driver, trip.TripId, w.Child.CardUid, w.HomeStopId));
        await FaceAsync(driver, h.HandoverId); // the child is now on the bus

        var request = new ReportEmergencyRequest("sos-" + Guid.NewGuid().ToString("N"), EmergencyType.Medical, "Child feels unwell", 21.17, 72.83, 10);
        var first = await Read<EmergencyDto>(await driver.PostAsJsonAsync("/api/driver/emergencies", request, Json.Options));
        var again = await Read<EmergencyDto>(await driver.PostAsJsonAsync("/api/driver/emergencies", request, Json.Options));
        Assert.Equal(first.EmergencyId, again.EmergencyId);
        Assert.Equal(trip.TripId, first.TripId);
        Assert.Equal(1, first.GuardiansNotified);
        Assert.True(first.AdminEmailsSent + first.AdminEmailsFailed >= 1); // every active admin was attempted

        var admin = await _api.AdminClientAsync();
        var open = await Read<List<EmergencyDto>>(await admin.GetAsync("/api/transport-ops/emergencies?unresolvedOnly=true"));
        Assert.Contains(open, e => e.EmergencyId == first.EmergencyId);
        Assert.Equal(EmergencyStatus.Acknowledged,
            (await Read<EmergencyDto>(await admin.PostAsync($"/api/transport-ops/emergencies/{first.EmergencyId}/acknowledge", null))).Status);
        Assert.Equal(EmergencyStatus.Acknowledged, (await Read<EmergencyDto>(await driver.GetAsync($"/api/driver/emergencies/{first.EmergencyId}"))).Status);
        var resolved = await Read<EmergencyDto>(await admin.PostAsJsonAsync($"/api/transport-ops/emergencies/{first.EmergencyId}/resolve",
            new ResolveEmergencyRequest("Parent collected the child at the next stop; school nurse informed."), Json.Options));
        Assert.Equal(EmergencyStatus.Resolved, resolved.Status);

        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync("/api/driver/emergencies", request, Json.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await driver.GetAsync("/api/transport-ops/emergencies")).StatusCode);
        var other = await ArrangeAsync();
        var (otherDriver, _) = await SignInDriverAsync(other);
        Assert.Equal(HttpStatusCode.NotFound, (await otherDriver.GetAsync($"/api/driver/emergencies/{first.EmergencyId}")).StatusCode);

        await using var db = _api.NewDb();
        Assert.True(await db.Notifications.AnyAsync(n => n.GuardianId == w.Child.GuardianId && n.RelatedEntityType == "BusEmergency"));
        Assert.True(await db.AuditEntries.AnyAsync(a => a.Action == "BusEmergencyResolved"));
        await driver.PostAsync($"/api/driver/trips/{trip.TripId}/end", null);
    }

    [Fact]
    public async Task SignIn_NeedsTheActivatedDevicesSecret()
    {
        var w = await ArrangeAsync();
        var (_, auth) = await SignInDriverAsync(w);
        var anon = _api.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await anon.PostAsJsonAsync("/api/driver/auth/login",
            new DriverLoginRequest(w.EmployeeCode, "Driver123", auth.DeviceSecret!), Json.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/driver/auth/login",
            new DriverLoginRequest(w.EmployeeCode, "Driver123", "some-other-phone"), Json.Options)).StatusCode);
    }
}
