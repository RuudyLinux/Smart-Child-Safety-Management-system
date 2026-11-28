using ChildGuard.Application.DTOs;
using ChildGuard.Application.Services;
using ChildGuard.Application.Tests.Fakes;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Tests;

public class TripServiceTests
{
    private readonly TripWorld _w = new();
    private readonly MutableTimeProvider _time;
    private readonly TripService _service;

    public TripServiceTests()
    {
        var (clock, time) = TestClock.Create(); // Fri 6 Nov 2026, 10:00 school time
        _time = time;
        _service = new TripService(_w.Trips, _w.Schedule, clock);
    }

    private async Task<TripDto> StartAsync(TripDirection direction = TripDirection.ToSchool)
    {
        var r = await _service.StartAsync(TripWorld.DriverId, new StartTripRequest(direction));
        Assert.True(r.Succeeded, r.Error);
        return r.Value!;
    }

    [Fact]
    public async Task Start_OpensActiveTripOnTheDriversBusAndRoute()
    {
        var trip = await StartAsync();
        Assert.Equal(TripState.Active, trip.State);
        Assert.Equal(_w.Bus.BusId, trip.BusId);
        Assert.Equal(_w.Route.RouteId, trip.RouteId);
        Assert.Equal(new DateOnly(2026, 11, 6), trip.ServiceDate);
    }

    [Fact]
    public async Task Start_RefusedWhenDriverIsNotAssignedToAnyBus()
    {
        var r = await _service.StartAsync(99, new StartTripRequest(TripDirection.ToSchool));
        Assert.False(r.Succeeded);
    }

    [Fact]
    public async Task Start_RefusedForAnotherDriversBus()
    {
        var other = new Bus { BusId = 6, BusNumber = "B-06", DriverId = 8, RouteId = 3, Route = _w.Route, Status = BusStatus.Active };
        _w.Trips.Buses.Add(other);
        var r = await _service.StartAsync(TripWorld.DriverId, new StartTripRequest(TripDirection.ToSchool, BusId: 6));
        Assert.False(r.Succeeded);
    }

    [Theory]
    [InlineData(BusStatus.Inactive)]
    [InlineData(BusStatus.UnderMaintenance)]
    [InlineData(BusStatus.OutOfService)]
    public async Task Start_RefusedWhenBusIsNotActive(BusStatus status)
    {
        _w.Bus.Status = status;
        Assert.False((await _service.StartAsync(TripWorld.DriverId, new StartTripRequest(TripDirection.ToSchool))).Succeeded);
    }

    [Fact]
    public async Task Start_RefusedWhenBusHasNoActiveRoute()
    {
        _w.Route.Status = RecordStatus.Inactive;
        Assert.False((await _service.StartAsync(TripWorld.DriverId, new StartTripRequest(TripDirection.ToSchool))).Succeeded);
        _w.Route.Status = RecordStatus.Active;
        _w.Bus.RouteId = null;
        _w.Bus.Route = null;
        Assert.False((await _service.StartAsync(TripWorld.DriverId, new StartTripRequest(TripDirection.ToSchool))).Succeeded);
    }

    [Fact]
    public async Task Start_RefusedWhenRouteHasNoActiveSchoolStop()
    {
        _w.School.Kind = RouteStopKind.Regular;
        var r = await _service.StartAsync(TripWorld.DriverId, new StartTripRequest(TripDirection.ToSchool));
        Assert.False(r.Succeeded);
        Assert.Contains("school stop", r.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Start_RefusedOnHolidayAndWeekend()
    {
        _w.Schedule.Holidays.Add(new DateOnly(2026, 11, 6));
        Assert.False((await _service.StartAsync(TripWorld.DriverId, new StartTripRequest(TripDirection.ToSchool))).Succeeded);
        _w.Schedule.Holidays.Clear();
        _time.Advance(TimeSpan.FromDays(1)); // Saturday
        Assert.False((await _service.StartAsync(TripWorld.DriverId, new StartTripRequest(TripDirection.ToSchool))).Succeeded);
    }

    [Fact]
    public async Task Start_RefusedWhileBusOrDriverHasAnOpenTrip()
    {
        await StartAsync();
        Assert.False((await _service.StartAsync(TripWorld.DriverId, new StartTripRequest(TripDirection.FromSchool))).Succeeded);

        // Another driver now assigned to the same bus cannot open a second trip on it.
        _w.Bus.DriverId = 8;
        Assert.False((await _service.StartAsync(8, new StartTripRequest(TripDirection.ToSchool))).Succeeded);
    }

    [Fact]
    public async Task Start_LostRaceOnUniqueKeyIsReportedNotThrown()
    {
        _w.Trips.FailNextSave = true;
        var r = await _service.StartAsync(TripWorld.DriverId, new StartTripRequest(TripDirection.ToSchool));
        Assert.False(r.Succeeded);
    }

    [Fact]
    public async Task PauseResume_OnlyFromTheRightState()
    {
        var trip = await StartAsync();
        Assert.False((await _service.ResumeAsync(TripWorld.DriverId, trip.TripId)).Succeeded);
        Assert.Equal(TripState.Paused, (await _service.PauseAsync(TripWorld.DriverId, trip.TripId)).Value!.State);
        Assert.False((await _service.PauseAsync(TripWorld.DriverId, trip.TripId)).Succeeded);
        Assert.Equal(TripState.Active, (await _service.ResumeAsync(TripWorld.DriverId, trip.TripId)).Value!.State);
    }

    [Fact]
    public async Task TripOperations_RefusedForAnotherDriver()
    {
        var trip = await StartAsync();
        Assert.False((await _service.PauseAsync(8, trip.TripId)).Succeeded);
        Assert.False((await _service.EndAsync(8, trip.TripId)).Succeeded);
        Assert.False((await _service.GetAsync(8, trip.TripId)).Succeeded);
    }

    [Fact]
    public async Task End_FlagsStudentsStillOnBoard_AndRecordsNoExit()
    {
        var trip = await StartAsync();
        var now = _time.UtcNow;
        _w.AddEvent(_w.Asha.StudentId, JourneyEventType.BusBoarding, now, trip.TripId);
        _w.AddEvent(_w.Ben.StudentId, JourneyEventType.BusBoarding, now, trip.TripId);
        _w.AddEvent(_w.Ben.StudentId, JourneyEventType.SchoolArrival, now.AddMinutes(20), trip.TripId);
        var eventsBefore = _w.Journey.Events.Count;

        var ended = (await _service.EndAsync(TripWorld.DriverId, trip.TripId)).Value!;

        Assert.Equal(TripState.Completed, ended.State);
        Assert.Equal(1, ended.OnboardAtEnd);
        var d = Assert.Single(ended.Discrepancies);
        Assert.Equal(_w.Asha.StudentId, d.StudentId);
        Assert.Equal(TripDiscrepancyKind.OnboardAtTripEnd, d.Kind);
        Assert.Equal(eventsBefore, _w.Journey.Events.Count);
    }

    [Fact]
    public async Task End_AfternoonTrip_FlagsStudentNotDroppedOff()
    {
        var trip = await StartAsync(TripDirection.FromSchool);
        _w.AddEvent(_w.Asha.StudentId, JourneyEventType.SchoolDeparture, _time.UtcNow, trip.TripId);
        var ended = (await _service.EndAsync(TripWorld.DriverId, trip.TripId)).Value!;
        Assert.Equal(_w.Asha.StudentId, Assert.Single(ended.Discrepancies).StudentId);
    }

    [Fact]
    public async Task End_FromPausedIsAllowed_AndAgainIsRefused()
    {
        var trip = await StartAsync();
        await _service.PauseAsync(TripWorld.DriverId, trip.TripId);
        Assert.True((await _service.EndAsync(TripWorld.DriverId, trip.TripId)).Succeeded);
        Assert.False((await _service.EndAsync(TripWorld.DriverId, trip.TripId)).Succeeded);
    }

    [Fact]
    public async Task Home_ListsRosterWithStopIssues()
    {
        _w.Assign(_w.Ben, pickup: null, drop: _w.School);
        var home = (await _service.GetHomeAsync(TripWorld.DriverId)).Value!;
        var bus = Assert.Single(home.Buses);
        var ben = bus.Roster.Single(r => r.StudentId == _w.Ben.StudentId);
        Assert.NotNull(ben.PickupStopIssue);
        Assert.NotNull(ben.DropStopIssue); // a school stop cannot be a home drop-off stop
        Assert.Null(bus.Roster.Single(r => r.StudentId == _w.Asha.StudentId).PickupStopIssue);
        Assert.Equal(3, bus.Stops.Count);
    }
}
