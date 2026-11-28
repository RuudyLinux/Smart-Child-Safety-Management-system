using ChildGuard.Application.DTOs;
using ChildGuard.Application.Services;
using ChildGuard.Application.Tests.Fakes;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Tests;

public class TripAdminServiceTests
{
    private readonly TripWorld _w = new();
    private readonly TripAdminService _service;
    private readonly TripService _trips;
    private readonly MutableTimeProvider _time;

    public TripAdminServiceTests()
    {
        var (clock, time) = TestClock.Create();
        _time = time;
        _service = new TripAdminService(_w.Trips, clock);
        _trips = new TripService(_w.Trips, _w.Schedule, clock);
    }

    [Fact]
    public async Task StopIssues_ListsOnlyStudentsWhoCannotBeHandedOver_WithReasons()
    {
        _w.Assign(_w.Ben, pickup: null, drop: _w.School);

        var issues = await _service.GetStopIssuesAsync();

        var ben = Assert.Single(issues);
        Assert.Equal(_w.Ben.StudentId, ben.StudentId);
        Assert.Equal(StopAssignmentRules.MissingPickup, ben.PickupIssue);
        Assert.Contains("school stop", ben.DropIssue);
        Assert.Equal(_w.Bus.BusNumber, ben.BusNumber);
    }

    [Fact]
    public async Task StopIssues_FlagsStopOnAnotherRoute()
    {
        var foreign = new RouteStop { RouteStopId = 90, RouteId = 77, Name = "Far away", Kind = RouteStopKind.Regular, Status = RecordStatus.Active };
        _w.Assign(_w.Asha, pickup: foreign, drop: _w.HomeA);
        var asha = Assert.Single(await _service.GetStopIssuesAsync());
        Assert.Contains("not on the bus's route", asha.PickupIssue);
        Assert.Null(asha.DropIssue);
    }

    [Fact]
    public async Task ResolveDiscrepancy_RecordsWhoAndWhy_Once()
    {
        var trip = (await _trips.StartAsync(TripWorld.DriverId, new StartTripRequest(TripDirection.ToSchool))).Value!;
        _w.AddEvent(_w.Asha.StudentId, JourneyEventType.BusBoarding, _time.UtcNow, trip.TripId);
        var d = (await _trips.EndAsync(TripWorld.DriverId, trip.TripId)).Value!.Discrepancies.Single();

        Assert.False((await _service.ResolveDiscrepancyAsync(d.DiscrepancyId, 1, new ResolveDiscrepancyRequest(" "))).Succeeded);
        Assert.True((await _service.ResolveDiscrepancyAsync(d.DiscrepancyId, 1, new ResolveDiscrepancyRequest("Parent collected at school gate; confirmed by phone."))).Succeeded);
        Assert.False((await _service.ResolveDiscrepancyAsync(d.DiscrepancyId, 1, new ResolveDiscrepancyRequest("again"))).Succeeded);
        var stored = _w.Trips.Discrepancies.Single();
        Assert.Equal(1, stored.ResolvedByAdminId);
        Assert.NotNull(stored.ResolvedAt);
        Assert.Empty(_w.Journey.Events.Where(e => e.EventType == JourneyEventType.SchoolArrival)); // resolving never invents a checkpoint
    }

    [Fact]
    public async Task ListTrips_ForADay()
    {
        await _trips.StartAsync(TripWorld.DriverId, new StartTripRequest(TripDirection.ToSchool));
        var list = await _service.ListTripsAsync(new DateOnly(2026, 11, 6));
        Assert.Single(list);
        Assert.Empty(await _service.ListTripsAsync(new DateOnly(2026, 11, 5)));
    }
}
