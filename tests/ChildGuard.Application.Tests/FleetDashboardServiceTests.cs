using ChildGuard.Application.DTOs;
using ChildGuard.Application.Services;
using ChildGuard.Application.Tests.Fakes;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Tests;

public class FleetDashboardServiceTests
{
    private readonly TripWorld _w = new();
    private readonly FakeLocationRepository _points = new();
    private readonly FakeEmergencyRepository _emergencies = new();
    private readonly MutableTimeProvider _time;
    private readonly TripService _trips;
    private readonly FleetDashboardService _service;
    private readonly Bus _idle;

    public FleetDashboardServiceTests()
    {
        var (clock, time) = TestClock.Create();
        _time = time;
        _w.Bus.Driver = new Driver { DriverId = TripWorld.DriverId, FullName = "Ravi Kumar", Phone = "9800000007" };
        _idle = new Bus { BusId = 6, BusNumber = "B-06", Capacity = 30, Status = BusStatus.Active, Route = _w.Route, RouteId = _w.Route.RouteId };
        var retired = new Bus { BusId = 7, BusNumber = "B-07", Capacity = 30, Status = BusStatus.OutOfService };
        _w.Trips.Buses.AddRange([_idle, retired]);
        _trips = new TripService(_w.Trips, _w.Schedule, clock);
        _service = new FleetDashboardService(_w.Trips, _points, _emergencies, clock, new LocationOptions());
    }

    private async Task<int> Start() => (await _trips.StartAsync(TripWorld.DriverId, new StartTripRequest(TripDirection.ToSchool))).Value!.TripId;

    private void Fix(int trip, double secondsAgo, double lat = 21.17, LocationFlag flag = LocationFlag.Ok) =>
        _points.Points.Add(new BusLocationPoint
        {
            BusTripId = trip, BusId = _w.Bus.BusId, RecordedAt = _time.UtcNow.AddSeconds(-secondsAgo), Latitude = lat, Longitude = 72.83,
            AccuracyMeters = 9, SpeedMps = 10, Flag = flag
        });

    [Fact]
    public async Task ListsBusesInService_NotRetiredOnes_WithDriverRouteAndAssignedCount()
    {
        var f = await _service.GetAsync();
        Assert.Equal([5, 6], f.Buses.Select(b => b.BusId).OrderBy(x => x));
        var b5 = f.Buses.Single(b => b.BusId == 5);
        Assert.Equal("Ravi Kumar", b5.DriverName);
        Assert.Equal("North", b5.RouteName);
        Assert.Equal(2, b5.AssignedStudents);
        Assert.Null(b5.Trip);
        Assert.Null(b5.Gps);
    }

    [Fact]
    public async Task OpenTrip_ShowsLivePosition_OnBoardAndCompletedCounts()
    {
        var trip = await Start();
        _w.AddEvent(_w.Asha.StudentId, JourneyEventType.BusBoarding, _time.UtcNow, trip);
        _w.AddEvent(_w.Ben.StudentId, JourneyEventType.BusBoarding, _time.UtcNow, trip);
        _w.AddEvent(_w.Ben.StudentId, JourneyEventType.SchoolArrival, _time.UtcNow.AddMinutes(1), trip);
        _time.Advance(TimeSpan.FromMinutes(2));
        Fix(trip, 20, 21.10);
        Fix(trip, 5, 21.20);
        Fix(trip, 1, 25.00, LocationFlag.Suspicious);

        var f = await _service.GetAsync();
        var b = f.Buses.Single(x => x.BusId == 5);
        Assert.Equal(TripState.Active, b.Trip!.State);
        Assert.Equal(1, b.Trip.OnBoard);
        Assert.Equal(1, b.Trip.Completed);
        Assert.Equal(TripGpsStatus.Live, b.Gps!.Status);
        Assert.Equal(21.20, b.Gps.Latitude); // only good fixes are the position
        Assert.Equal(1, b.Gps.SuspiciousPoints);
        Assert.Equal(36, b.Gps.SpeedKmh!.Value, 1);
        Assert.Equal(1, f.Totals.ActiveTrips);
        Assert.Equal(1, f.Totals.GpsLive);
        Assert.Equal(1, f.Totals.StudentsOnBoard);
    }

    [Fact]
    public async Task StaleAndMissingGps_AreCounted()
    {
        var trip = await Start();
        _time.Advance(TimeSpan.FromMinutes(5));
        var f = await _service.GetAsync();
        Assert.Equal(TripGpsStatus.NoData, f.Buses.Single(b => b.BusId == 5).Gps!.Status);
        Assert.Equal(1, f.Totals.GpsNoData);

        Fix(trip, 200);
        f = await _service.GetAsync();
        Assert.Equal(TripGpsStatus.Stale, f.Buses.Single(b => b.BusId == 5).Gps!.Status);
        Assert.Equal(1, f.Totals.GpsStale);
    }

    [Fact]
    public async Task OpenEmergency_IsAttachedToItsBus_AndResolvedOnesAreNot()
    {
        await Start();
        _emergencies.Items.Add(new BusEmergency { BusEmergencyId = 1, BusId = 5, Bus = _w.Bus, DriverId = TripWorld.DriverId, Driver = _w.Bus.Driver!,
            Type = EmergencyType.Medical, Status = EmergencyStatus.Open, ClientReportId = "a", ReceivedAt = _time.UtcNow });
        _emergencies.Items.Add(new BusEmergency { BusEmergencyId = 2, BusId = 6, Bus = _idle, DriverId = 9, Driver = new Driver { FullName = "X" },
            Type = EmergencyType.Accident, Status = EmergencyStatus.Resolved, ClientReportId = "b", ReceivedAt = _time.UtcNow });

        var f = await _service.GetAsync();
        Assert.Equal(1, f.Buses.Single(b => b.BusId == 5).OpenEmergencyId);
        Assert.Equal(EmergencyType.Medical, f.Buses.Single(b => b.BusId == 5).OpenEmergencyType);
        Assert.Null(f.Buses.Single(b => b.BusId == 6).OpenEmergencyId);
        Assert.Single(f.OpenEmergencies);
        Assert.Equal(1, f.Totals.OpenEmergencies);
    }

    [Fact]
    public async Task EndedTrip_LeavesTheBusWithoutTripOrPosition_AndCountsDiscrepancies()
    {
        var trip = await Start();
        _w.AddEvent(_w.Asha.StudentId, JourneyEventType.BusBoarding, _time.UtcNow, trip);
        Fix(trip, 0);
        await _trips.EndAsync(TripWorld.DriverId, trip);

        var f = await _service.GetAsync();
        var b = f.Buses.Single(x => x.BusId == 5);
        Assert.Null(b.Trip);
        Assert.Null(b.Gps);
        Assert.Equal(1, f.Totals.UnresolvedDiscrepancies);
    }

    [Fact]
    public async Task BusWithAnOpenTripStaysListedEvenIfTakenOutOfService()
    {
        await Start();
        _w.Bus.Status = BusStatus.UnderMaintenance;
        Assert.Contains((await _service.GetAsync()).Buses, b => b.BusId == 5 && b.Trip is not null);
    }
}
