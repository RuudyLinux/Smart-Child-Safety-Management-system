using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Services;

/// <summary>
/// Trip lifecycle: (none) -Start-> Active &lt;-Pause/Resume-> Paused; Active|Paused -End-> Completed.
/// Only the bus's assigned driver can operate a trip, one open trip per bus and per driver (also enforced by unique
/// keys). Ending never records an exit: anyone the records still show on the bus becomes a TripDiscrepancy.
/// </summary>
public class TripService : ITripService
{
    public const string TripNotFound = "Trip not found.";
    public const string LostRace = "Another trip was opened for this bus or driver at the same moment. Reload and try again.";

    private readonly ITripRepository _trips;
    private readonly ISchoolScheduleProvider _schedule;
    private readonly SchoolClock _clock;
    private readonly IAuditTrail _audit;
    private readonly IParentTrackingService? _parents;

    public TripService(ITripRepository trips, ISchoolScheduleProvider schedule, SchoolClock clock, IAuditTrail? audit = null,
        IParentTrackingService? parents = null)
    {
        _parents = parents;
        _trips = trips;
        _schedule = schedule;
        _clock = clock;
        _audit = audit ?? NullAuditTrail.Instance;
    }

    public async Task<Result<DriverHomeDto>> GetHomeAsync(int driverId, CancellationToken ct = default)
    {
        var buses = await _trips.GetDriverBusesAsync(driverId, ct);
        var dtos = new List<DriverBusDto>();
        foreach (var bus in buses.OrderBy(b => b.BusNumber))
            dtos.Add(await BusDtoAsync(bus, ct));
        var open = await _trips.GetOpenTripForDriverAsync(driverId, ct);
        var driver = buses.FirstOrDefault()?.Driver;
        return Result<DriverHomeDto>.Success(new DriverHomeDto(driverId, driver?.FullName ?? "", driver?.EmployeeCode, dtos,
            open is null ? null : await ToDtoAsync(open, ct)));
    }

    public async Task<Result<TripDto>> StartAsync(int driverId, StartTripRequest request, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(request.Direction)) return Result<TripDto>.Failure("Choose the trip direction.");

        var buses = await _trips.GetDriverBusesAsync(driverId, ct);
        Bus? bus = request.BusId is int id ? buses.FirstOrDefault(b => b.BusId == id)
            : buses.Count == 1 ? buses[0] : null;
        if (bus is null)
            return Result<TripDto>.Failure(buses.Count == 0
                ? "You are not assigned to a bus. Ask the school office to assign you."
                : request.BusId is null ? "Choose which bus this trip is for." : "You are not the assigned driver of that bus.");
        if (bus.Status != BusStatus.Active) return Result<TripDto>.Failure($"Bus {bus.BusNumber} is {bus.Status} and cannot run a trip.");
        if (bus.RouteId is not int routeId || bus.Route is null || bus.Route.Status != RecordStatus.Active)
            return Result<TripDto>.Failure($"Bus {bus.BusNumber} has no active route.");
        if (!bus.Route.Stops.Any(s => s.Kind == RouteStopKind.School && s.Status == RecordStatus.Active))
            return Result<TripDto>.Failure($"Route {bus.Route.RouteName} has no active school stop. Ask the school office to mark the school stop.");

        var today = _clock.Today;
        var schedule = await _schedule.GetAsync(today, today, ct);
        if (!schedule.IsSchoolDay(today)) return Result<TripDto>.Failure("Today is not a school day.");

        if (await _trips.GetOpenTripForDriverAsync(driverId, ct) is not null)
            return Result<TripDto>.Failure("You already have an open trip. End it before starting another.");
        if (await _trips.GetOpenTripForBusAsync(bus.BusId, ct) is not null)
            return Result<TripDto>.Failure($"Bus {bus.BusNumber} already has an open trip.");

        var trip = new BusTrip
        {
            BusId = bus.BusId, Bus = bus, RouteId = routeId, Route = bus.Route, DriverId = driverId, Direction = request.Direction,
            ServiceDate = today, State = TripState.Active, StartedAt = _clock.UtcNow
        };
        await _trips.AddTripAsync(trip, ct);
        try
        {
            await _audit.SaveWithAuditAsync(_trips.SaveChangesAsync, () => new AuditEvent("TripStarted", "BusTrip", trip.BusTripId,
                $"{request.Direction} trip started on bus {bus.BusNumber}"), ct);
        }
        catch (ConcurrencyConflictException)
        {
            return Result<TripDto>.Failure(LostRace);
        }
        if (_parents is not null) await _parents.OnTripStartedAsync(trip, ct);
        return Result<TripDto>.Success(await ToDtoAsync(trip, ct));
    }

    public Task<Result<TripDto>> PauseAsync(int driverId, int tripId, CancellationToken ct = default) =>
        TransitionAsync(driverId, tripId, TripState.Active, TripState.Paused, "TripPaused", "Only an active trip can be paused.", ct);

    public Task<Result<TripDto>> ResumeAsync(int driverId, int tripId, CancellationToken ct = default) =>
        TransitionAsync(driverId, tripId, TripState.Paused, TripState.Active, "TripResumed", "Only a paused trip can be resumed.", ct);

    public async Task<Result<TripDto>> EndAsync(int driverId, int tripId, CancellationToken ct = default)
    {
        var trip = await _trips.GetTripAsync(tripId, ct);
        if (trip is null || trip.DriverId != driverId) return Result<TripDto>.Failure(TripNotFound);
        if (!trip.IsOpen) return Result<TripDto>.Failure("This trip has already ended.");

        var now = _clock.UtcNow;
        var studentIds = await _trips.GetTripStudentIdsAsync(trip.BusTripId, ct);
        var latest = await _trips.GetLatestEventsAsync(studentIds, _clock.StartOfDayUtc(trip.ServiceDate), ct);
        var onboard = latest.Where(e => e.BusTripId == trip.BusTripId && LeavesStudentOnBus(trip.Direction, e.EventType)).ToList();
        foreach (var e in onboard)
            await _trips.AddDiscrepancyAsync(new TripDiscrepancy
            {
                BusTripId = trip.BusTripId, StudentId = e.StudentId, Kind = TripDiscrepancyKind.OnboardAtTripEnd, CreatedAt = now
            }, ct);

        trip.State = TripState.Completed;
        trip.EndedAt = now;
        trip.PausedAt = null;
        trip.OnboardAtEnd = onboard.Count;
        trip.Version++;
        _audit.Record(new AuditEvent("TripEnded", "BusTrip", trip.BusTripId,
            onboard.Count == 0 ? "Trip ended" : $"Trip ended with {onboard.Count} student(s) still recorded on board"));
        try { await _trips.SaveChangesAsync(ct); }
        catch (ConcurrencyConflictException) { return Result<TripDto>.Failure("This trip was changed at the same moment. Reload and try again."); }
        if (_parents is not null) await _parents.OnTripEndedAsync(trip, ct);
        return Result<TripDto>.Success(await ToDtoAsync(trip, ct));
    }

    public async Task<Result<TripDto>> GetAsync(int driverId, int tripId, CancellationToken ct = default)
    {
        var trip = await _trips.GetTripAsync(tripId, ct);
        return trip is null || trip.DriverId != driverId
            ? Result<TripDto>.Failure(TripNotFound)
            : Result<TripDto>.Success(await ToDtoAsync(trip, ct));
    }

    /// <summary>A trip's own last event that means the student boarded and has not yet got off.</summary>
    public static bool LeavesStudentOnBus(TripDirection direction, JourneyEventType last) =>
        (direction, last) is (TripDirection.ToSchool, JourneyEventType.BusBoarding)
            or (TripDirection.FromSchool, JourneyEventType.SchoolDeparture);

    // ------------------------------------------------------------------ helpers

    private async Task<Result<TripDto>> TransitionAsync(int driverId, int tripId, TripState from, TripState to,
        string action, string wrongState, CancellationToken ct)
    {
        var trip = await _trips.GetTripAsync(tripId, ct);
        if (trip is null || trip.DriverId != driverId) return Result<TripDto>.Failure(TripNotFound);
        if (trip.State != from) return Result<TripDto>.Failure(wrongState);
        trip.State = to;
        trip.PausedAt = to == TripState.Paused ? _clock.UtcNow : null;
        trip.Version++;
        _audit.Record(new AuditEvent(action, "BusTrip", trip.BusTripId, $"Trip {to.ToString().ToLowerInvariant()}"));
        try { await _trips.SaveChangesAsync(ct); }
        catch (ConcurrencyConflictException) { return Result<TripDto>.Failure("This trip was changed at the same moment. Reload and try again."); }
        return Result<TripDto>.Success(await ToDtoAsync(trip, ct));
    }

    private async Task<DriverBusDto> BusDtoAsync(Bus bus, CancellationToken ct)
    {
        var stops = (bus.Route?.Stops ?? []).Where(s => s.Status == RecordStatus.Active).OrderBy(s => s.Sequence)
            .Select(s => new TripStopDto(s.RouteStopId, s.Sequence, s.Name, s.Address, s.Kind, s.PickupTime, s.DropTime, s.Latitude, s.Longitude)).ToList();
        var roster = await _trips.GetBusRosterAsync(bus.BusId, ct);
        var latest = (await _trips.GetLatestEventsAsync(roster.Select(a => a.StudentId).ToList(), _clock.TodayStartUtc, ct))
            .ToDictionary(e => e.StudentId);
        var open = await _trips.GetOpenTripForBusAsync(bus.BusId, ct);
        var students = roster.OrderBy(a => a.Student.FullName).Select(a =>
        {
            latest.TryGetValue(a.StudentId, out var last);
            var onBus = open is not null && last?.BusTripId == open.BusTripId && LeavesStudentOnBus(open.Direction, last.EventType);
            return new RosterStudentDto(a.StudentId, a.Student.FullName, a.Student.Grade,
                a.PickupStopId, a.PickupStop?.Name, a.DropStopId, a.DropStop?.Name,
                StopAssignmentRules.PickupIssue(a, bus.RouteId), StopAssignmentRules.DropIssue(a, bus.RouteId),
                last?.EventType, onBus);
        }).ToList();
        return new DriverBusDto(bus.BusId, bus.BusNumber, bus.RegistrationNumber, bus.Capacity, bus.RouteId, bus.Route?.RouteName, stops, students);
    }

    private async Task<TripDto> ToDtoAsync(BusTrip t, CancellationToken ct)
    {
        var discrepancies = (await _trips.GetDiscrepanciesAsync(t.BusTripId, ct))
            .Select(d => new TripDiscrepancyDto(d.TripDiscrepancyId, d.StudentId, d.Student?.FullName ?? "", d.Kind, d.CreatedAt, d.ResolvedAt, d.Resolution))
            .ToList();
        return new TripDto(t.BusTripId, t.BusId, t.Bus?.BusNumber ?? "", t.RouteId, t.Route?.RouteName, t.DriverId, t.Direction, t.State,
            t.ServiceDate, t.StartedAt, t.PausedAt, t.EndedAt, t.OnboardAtEnd, discrepancies);
    }
}
