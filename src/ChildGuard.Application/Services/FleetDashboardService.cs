using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Services;

/// <summary>
/// The admin live fleet view. Lists every bus in service (and any bus that still has an open trip), with its driver,
/// route, open trip, the trip's on-board count from recorded checkpoints, and its GPS position. Only good (Ok) fixes are
/// ever shown as a position; stale and missing GPS are reported as such. Read-only.
/// </summary>
public class FleetDashboardService : IFleetDashboardService
{
    private readonly ITripRepository _trips;
    private readonly ILocationRepository _locations;
    private readonly IEmergencyRepository _emergencies;
    private readonly SchoolClock _clock;
    private readonly LocationOptions _options;

    public FleetDashboardService(ITripRepository trips, ILocationRepository locations, IEmergencyRepository emergencies, SchoolClock clock, LocationOptions options)
    {
        _trips = trips;
        _locations = locations;
        _emergencies = emergencies;
        _clock = clock;
        _options = options;
    }

    public async Task<FleetDashboardDto> GetAsync(CancellationToken ct = default)
    {
        var now = _clock.UtcNow;
        var openTrips = (await _trips.ListOpenTripsAsync(ct)).ToDictionary(t => t.BusId);
        var buses = (await _trips.GetAllBusesAsync(ct))
            .Where(b => b.Status == BusStatus.Active || openTrips.ContainsKey(b.BusId))
            .OrderBy(b => openTrips.ContainsKey(b.BusId) ? 0 : 1).ThenBy(b => b.BusNumber)
            .ToList();
        var emergencies = await _emergencies.ListAsync(unresolvedOnly: true, take: 200, ct);
        var openByBus = emergencies.GroupBy(e => e.BusId).ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.ReceivedAt).First());

        var rows = new List<FleetBusDto>();
        foreach (var bus in buses)
        {
            var roster = await _trips.GetBusRosterAsync(bus.BusId, ct);
            FleetTripDto? trip = null;
            FleetGpsDto? gps = null;
            if (openTrips.TryGetValue(bus.BusId, out var t))
            {
                trip = await TripAsync(t, ct);
                gps = await GpsAsync(t, now, ct);
            }
            openByBus.TryGetValue(bus.BusId, out var emergency);
            rows.Add(new FleetBusDto(bus.BusId, bus.BusNumber, bus.RegistrationNumber, bus.Status, bus.Capacity,
                bus.DriverId, bus.Driver?.FullName, bus.Driver?.Phone, bus.RouteId, bus.Route?.RouteName,
                roster.Count, trip, gps, emergency?.BusEmergencyId, emergency?.Type));
        }

        var withGps = rows.Where(r => r.Gps is not null).Select(r => r.Gps!.Status).ToList();
        var totals = new FleetTotalsDto(
            rows.Count,
            rows.Count(r => r.Trip?.State == TripState.Active),
            rows.Count(r => r.Trip?.State == TripState.Paused),
            withGps.Count(s => s == TripGpsStatus.Live),
            withGps.Count(s => s == TripGpsStatus.Stale),
            withGps.Count(s => s == TripGpsStatus.NoData),
            rows.Sum(r => r.Trip?.OnBoard ?? 0),
            emergencies.Count,
            (await _trips.ListUnresolvedDiscrepanciesAsync(ct)).Count);

        return new FleetDashboardDto(now, totals, rows,
            emergencies.Select(e => new FleetEmergencyDto(e.BusEmergencyId, e.Type, e.Status, e.BusId, e.Bus?.BusNumber ?? "",
                e.Driver?.FullName ?? "", e.ReceivedAt, e.Latitude, e.Longitude)).ToList());
    }

    private async Task<FleetTripDto> TripAsync(BusTrip t, CancellationToken ct)
    {
        var ids = await _trips.GetTripStudentIdsAsync(t.BusTripId, ct);
        var latest = await _trips.GetLatestEventsAsync(ids, _clock.StartOfDayUtc(t.ServiceDate), ct);
        var onTrip = latest.Where(e => e.BusTripId == t.BusTripId).ToList();
        var done = t.Direction == TripDirection.ToSchool ? JourneyEventType.SchoolArrival : JourneyEventType.BusDropoff;
        var handovers = await _trips.ListHandoversAsync(t.BusTripId, ct);
        return new FleetTripDto(t.BusTripId, t.Direction, t.State, t.StartedAt,
            onTrip.Count(e => TripService.LeavesStudentOnBus(t.Direction, e.EventType)),
            onTrip.Count(e => e.EventType == done),
            handovers.Count(h => h.State == HandoverState.Rejected),
            handovers.Count(h => h.State == HandoverState.AwaitingFace));
    }

    private async Task<FleetGpsDto> GpsAsync(BusTrip t, DateTime now, CancellationToken ct)
    {
        var fix = await _locations.GetLastGoodAsync(t.BusTripId, ct);
        var (_, suspicious, _) = await _locations.CountAsync(t.BusTripId, ct);
        double? age = fix is null ? null : Math.Max(0, (now - fix.RecordedAt).TotalSeconds);
        var status = fix is null ? TripGpsStatus.NoData : age > _options.StaleSeconds ? TripGpsStatus.Stale : TripGpsStatus.Live;
        return new FleetGpsDto(status, fix?.Latitude, fix?.Longitude, fix?.AccuracyMeters, fix?.SpeedMps * 3.6, fix?.HeadingDegrees,
            fix?.RecordedAt, age, suspicious);
    }
}
