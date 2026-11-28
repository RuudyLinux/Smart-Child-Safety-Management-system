using ChildGuard.Application.DTOs;
using ChildGuard.Application.Services;
using ChildGuard.Application.Tests.Fakes;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Tests;

public class ParentTrackingServiceTests
{
    private readonly TripWorld _w = new();
    private readonly FakeLocationRepository _points = new();
    private readonly FakeStudentRepository _students = new();
    private readonly FakeNotificationRepository _notifications = new();
    private readonly FakePushNotificationSender _push = new();
    private readonly MutableTimeProvider _time;
    private readonly ParentTrackingService _parents;
    private readonly TripService _trips;
    private readonly LocationService _locations;

    private const int AshaMum = 1, BenDad = 2, Stranger = 9;

    public ParentTrackingServiceTests()
    {
        var (clock, time) = TestClock.Create();
        _time = time;
        (_w.HomeA.Latitude, _w.HomeA.Longitude) = (21.1702, 72.8311);
        (_w.HomeB.Latitude, _w.HomeB.Longitude) = (21.2050, 72.8500); // about 4.3 km from HomeA
        (_w.School.Latitude, _w.School.Longitude) = (21.2500, 72.9000);
        _w.Bus.Driver = new Driver { DriverId = TripWorld.DriverId, FullName = "Ravi Kumar" };
        _students.Students.AddRange([_w.Asha, _w.Ben]);
        Link(AshaMum, _w.Asha);
        Link(BenDad, _w.Ben);

        var locationOptions = new LocationOptions();
        _parents = new ParentTrackingService(_w.Trips, _points, _w.Journey, _students, _notifications, _push, clock,
            locationOptions, new ParentTrackingOptions());
        _trips = new TripService(_w.Trips, _w.Schedule, clock, parents: _parents);
        _locations = new LocationService(_w.Trips, _points, clock, locationOptions, _parents);
    }

    private void Link(int guardianId, Student s) =>
        _students.Links.Add(new StudentGuardian
        {
            StudentId = s.StudentId, GuardianId = guardianId, IsAuthorizedForPickup = true,
            Guardian = new Guardian { GuardianId = guardianId, FullName = $"G{guardianId}", Email = $"g{guardianId}@x", PasswordHash = "x", Status = RecordStatus.Active }
        });

    private async Task<int> Start(TripDirection d = TripDirection.ToSchool) =>
        (await _trips.StartAsync(TripWorld.DriverId, new StartTripRequest(d))).Value!.TripId;

    private Task Fix(int trip, double lat, double lon, double secondsAgo = 0, double acc = 8) =>
        _locations.IngestAsync(TripWorld.DriverId, trip, new LocationBatchRequest([new(_time.UtcNow.AddSeconds(-secondsAgo), lat, lon, acc, 8, 0)]));

    private List<Notification> For(int guardianId) => _notifications.Notifications.Where(n => n.GuardianId == guardianId).ToList();

    // ------------------------------------------------------------------ view

    [Fact]
    public async Task Live_IsOnlyForTheChildsOwnGuardian()
    {
        Assert.Null(await _parents.GetLiveAsync(Stranger, _w.Asha.StudentId));
        Assert.Null(await _parents.GetLiveAsync(BenDad, _w.Asha.StudentId));
        Assert.NotNull(await _parents.GetLiveAsync(AshaMum, _w.Asha.StudentId));
    }

    [Fact]
    public async Task Live_NoBusAssigned()
    {
        _w.Journey.ActiveAssignments.Remove(_w.Asha.StudentId);
        var v = (await _parents.GetLiveAsync(AshaMum, _w.Asha.StudentId))!;
        Assert.False(v.HasBus);
        Assert.Null(v.Gps);
    }

    [Fact]
    public async Task Live_NoTrip_ShowsBusRouteAndStopsButNoPosition()
    {
        var v = (await _parents.GetLiveAsync(AshaMum, _w.Asha.StudentId))!;
        Assert.True(v.HasBus);
        Assert.Equal("B-05", v.BusNumber);
        Assert.Equal("Ravi Kumar", v.DriverName);
        Assert.Null(v.Trip);
        Assert.Null(v.Gps);
        Assert.Equal(ParentStudentStatus.NoTripToday, v.StudentStatus);
        Assert.True(v.Stops.Single(s => s.StopId == _w.HomeA.RouteStopId).IsPickup);
        Assert.Equal(3, v.Stops.Count);
    }

    [Fact]
    public async Task Live_OpenTrip_ShowsPositionAndEtaToThePickupStop()
    {
        var trip = await Start();
        _time.Advance(TimeSpan.FromMinutes(3));
        // Driving towards Asha's stop at about 36 km/h, 2 km away.
        await Fix(trip, 21.1882, 72.8311, secondsAgo: 60);
        await Fix(trip, 21.1882 - 0.006, 72.8311);

        var v = (await _parents.GetLiveAsync(AshaMum, _w.Asha.StudentId))!;
        Assert.Equal(TripGpsStatus.Live, v.Gps!.Status);
        Assert.Equal(21.1822, v.Gps.Latitude!.Value, 4);
        Assert.Equal(ParentStudentStatus.WaitingForBus, v.StudentStatus);
        Assert.NotNull(v.Eta);
        Assert.Equal(_w.HomeA.RouteStopId, v.Eta!.StopId);
        Assert.InRange(v.Eta.Minutes, 2, 6);
    }

    [Fact]
    public async Task Live_NoEtaWithTooLittleGpsData()
    {
        var trip = await Start();
        _time.Advance(TimeSpan.FromMinutes(1));
        await Fix(trip, 21.18, 72.8311);
        var v = (await _parents.GetLiveAsync(AshaMum, _w.Asha.StudentId))!;
        Assert.Null(v.Eta);
        Assert.False(string.IsNullOrWhiteSpace(v.EtaNote));
    }

    [Fact]
    public async Task Live_StaleGps_ShowsLastPositionButNoEta()
    {
        var trip = await Start();
        _time.Advance(TimeSpan.FromMinutes(1));
        await Fix(trip, 21.19, 72.8311, 30);
        await Fix(trip, 21.185, 72.8311);
        _time.Advance(TimeSpan.FromMinutes(5));
        var v = (await _parents.GetLiveAsync(AshaMum, _w.Asha.StudentId))!;
        Assert.Equal(TripGpsStatus.Stale, v.Gps!.Status);
        Assert.NotNull(v.Gps.Latitude);
        Assert.Null(v.Eta);
    }

    [Fact]
    public async Task Live_ChildOnBus_AfternoonEtaIsToTheDropStop()
    {
        _w.AddEvent(_w.Asha.StudentId, JourneyEventType.SchoolArrival, _time.UtcNow.AddHours(-3));
        var trip = await Start(TripDirection.FromSchool);
        _w.AddEvent(_w.Asha.StudentId, JourneyEventType.SchoolDeparture, _time.UtcNow, trip);
        _time.Advance(TimeSpan.FromMinutes(3));
        await Fix(trip, 21.2000, 72.8311, 60);
        await Fix(trip, 21.1950, 72.8311);
        var v = (await _parents.GetLiveAsync(AshaMum, _w.Asha.StudentId))!;
        Assert.Equal(ParentStudentStatus.OnBus, v.StudentStatus);
        Assert.Equal(_w.HomeA.RouteStopId, v.Eta!.StopId);
    }

    [Fact]
    public async Task Live_AfterTheTripEnded_NoPosition()
    {
        var trip = await Start();
        _time.Advance(TimeSpan.FromMinutes(1));
        await Fix(trip, 21.18, 72.8311);
        await _trips.EndAsync(TripWorld.DriverId, trip);
        var v = (await _parents.GetLiveAsync(AshaMum, _w.Asha.StudentId))!;
        Assert.Equal(TripState.Completed, v.Trip!.State);
        Assert.Null(v.Gps);
        Assert.Null(v.Eta);
    }

    // ------------------------------------------------------------------ alerts

    [Fact]
    public async Task TripStartAndEnd_NotifyEveryGuardianOnTheBusOnce()
    {
        var trip = await Start();
        Assert.Single(For(AshaMum), n => n.Type == NotificationType.Transport && n.Title.Contains("started"));
        Assert.Single(For(BenDad), n => n.Title.Contains("started"));
        Assert.Empty(For(Stranger));
        Assert.Equal(2, _push.Sent.Count);

        await _trips.EndAsync(TripWorld.DriverId, trip);
        Assert.Single(For(AshaMum), n => n.Title.Contains("ended"));
    }

    [Fact]
    public async Task GuardianOfTwoChildrenOnTheBus_GetsOneTripStartedNotice()
    {
        Link(AshaMum, _w.Ben);
        await Start();
        Assert.Single(For(AshaMum), n => n.Title.Contains("started"));
    }

    [Fact]
    public async Task Approaching_NotifiesOnlyThatStudentsGuardians_Once()
    {
        var trip = await Start();
        _time.Advance(TimeSpan.FromMinutes(2));
        await Fix(trip, 21.1730, 72.8311); // about 310 m from HomeA
        _time.Advance(TimeSpan.FromSeconds(10));
        await Fix(trip, 21.1720, 72.8311);

        Assert.Single(For(AshaMum), n => n.Title.Contains("approaching"));
        Assert.DoesNotContain(For(BenDad), n => n.Title.Contains("approaching"));
        Assert.Single(_w.Trips.Alerts, a => a.Kind == TripAlertKind.ApproachingStop);
    }

    [Fact]
    public async Task Approaching_NotSentWhenTheChildAlreadyBoarded()
    {
        var trip = await Start();
        _w.AddEvent(_w.Asha.StudentId, JourneyEventType.BusBoarding, _time.UtcNow, trip);
        _time.Advance(TimeSpan.FromMinutes(2));
        await Fix(trip, 21.1705, 72.8311);
        Assert.DoesNotContain(For(AshaMum), n => n.Title.Contains("approaching"));
    }

    [Fact]
    public async Task Approaching_IgnoresSuspiciousAndLowAccuracyFixes()
    {
        var trip = await Start();
        _time.Advance(TimeSpan.FromMinutes(2));
        await Fix(trip, 21.1705, 72.8311, acc: 400);
        Assert.DoesNotContain(For(AshaMum), n => n.Title.Contains("approaching"));
    }

    [Fact]
    public async Task Afternoon_ApproachingDropStop_OnlyWhileTheChildIsOnTheBus()
    {
        _w.AddEvent(_w.Asha.StudentId, JourneyEventType.SchoolArrival, _time.UtcNow.AddHours(-3));
        _w.AddEvent(_w.Ben.StudentId, JourneyEventType.SchoolArrival, _time.UtcNow.AddHours(-3));
        var trip = await Start(TripDirection.FromSchool);
        _w.AddEvent(_w.Asha.StudentId, JourneyEventType.SchoolDeparture, _time.UtcNow, trip); // Ben not on the bus
        _time.Advance(TimeSpan.FromMinutes(5));
        await Fix(trip, 21.1710, 72.8311);
        _time.Advance(TimeSpan.FromMinutes(5));
        await Fix(trip, 21.2045, 72.8500);
        Assert.Single(For(AshaMum), n => n.Title.Contains("approaching"));
        Assert.DoesNotContain(For(BenDad), n => n.Title.Contains("approaching"));
    }

    [Fact]
    public async Task GpsInterrupted_NotifiedOncePerInterruption()
    {
        var trip = await Start();
        _time.Advance(TimeSpan.FromMinutes(1));
        await Fix(trip, 21.19, 72.8311);

        _time.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(1, await _parents.CheckGpsAsync());
        Assert.Equal(0, await _parents.CheckGpsAsync());
        Assert.Single(For(AshaMum), n => n.Title.Contains("GPS"));

        await Fix(trip, 21.188, 72.8311); // back
        Assert.Null(_w.Trips.Trips.Single().GpsInterruptedAt);
        _time.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(1, await _parents.CheckGpsAsync());
        Assert.Equal(2, For(AshaMum).Count(n => n.Title.Contains("GPS")));
    }

    [Fact]
    public async Task GpsInterrupted_AlsoWhenNoFixEverArrived()
    {
        await Start();
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(0, await _parents.CheckGpsAsync()); // still within the grace period
        _time.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(1, await _parents.CheckGpsAsync());
    }

    [Fact]
    public async Task GpsCheck_IgnoresEndedTrips()
    {
        var trip = await Start();
        await _trips.EndAsync(TripWorld.DriverId, trip);
        _time.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(0, await _parents.CheckGpsAsync());
    }
}
