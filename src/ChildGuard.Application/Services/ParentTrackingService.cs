using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Services;

/// <summary>Parent tracking policy (configuration section "ParentTracking").</summary>
public sealed class ParentTrackingOptions
{
    /// <summary>The bus within this distance of the child's stop raises "bus approaching" (once per trip and stop).</summary>
    public double ApproachRadiusMeters { get; set; } = 500;
    /// <summary>Recent good fixes from this window give the average speed for an arrival estimate.</summary>
    public int EtaWindowMinutes { get; set; } = 5;
    public int MinEtaFixes { get; set; } = 2;
    /// <summary>Roads are longer than the straight line: distance is multiplied by this.</summary>
    public double RoadFactor { get; set; } = 1.3;
    public double MinEtaSpeedKmh { get; set; } = 10;
    public double MaxEtaSpeedKmh { get; set; } = 50;
    /// <summary>How often the API checks open trips for GPS interruptions. 0 disables the check.</summary>
    public int MonitorSeconds { get; set; } = 60;
}

/// <summary>
/// The guardian's view of their own child's bus and the alerts raised from stored trip data. A guardian sees only the
/// bus their child is assigned to, the live position only while that bus has an open trip, and never anything about
/// other students. Alerts are idempotent: each is logged in TripAlerts and sent once.
/// </summary>
public class ParentTrackingService : IParentTrackingService
{
    private readonly ITripRepository _trips;
    private readonly ILocationRepository _locations;
    private readonly IJourneyRepository _journey;
    private readonly IStudentRepository _students;
    private readonly INotificationRepository _notifications;
    private readonly IPushNotificationSender _push;
    private readonly SchoolClock _clock;
    private readonly LocationOptions _locationOptions;
    private readonly ParentTrackingOptions _options;

    public ParentTrackingService(ITripRepository trips, ILocationRepository locations, IJourneyRepository journey, IStudentRepository students,
        INotificationRepository notifications, IPushNotificationSender push, SchoolClock clock, LocationOptions locationOptions, ParentTrackingOptions options)
    {
        _trips = trips;
        _locations = locations;
        _journey = journey;
        _students = students;
        _notifications = notifications;
        _push = push;
        _clock = clock;
        _locationOptions = locationOptions;
        _options = options;
    }

    // ------------------------------------------------------------------ view

    public async Task<BusLiveDto?> GetLiveAsync(int guardianId, int studentId, CancellationToken ct = default)
    {
        var links = await _students.GetLinkedGuardiansAsync(studentId, ct);
        if (!links.Any(l => l.GuardianId == guardianId)) return null;
        var student = await _students.GetByIdAsync(studentId, ct);
        if (student is null) return null;

        var now = _clock.UtcNow;
        var last = await _journey.GetLastEventSinceAsync(studentId, _clock.TodayStartUtc, ct);
        var assignment = await _journey.GetActiveBusAssignmentAsync(studentId, ct);
        var bus = assignment is null ? null : await _trips.GetBusAsync(assignment.BusId, ct);
        if (assignment is null || bus is null)
            return new BusLiveDto(studentId, student.FullName, false, null, null, null, null, [], null, null, null, null,
                ParentStudentStatus.NoTripToday, last?.EventType, last?.Timestamp, now);

        var stops = (bus.Route?.Stops ?? []).Where(s => s.Status == RecordStatus.Active).OrderBy(s => s.Sequence)
            .Select(s => new LiveStopDto(s.RouteStopId, s.Sequence, s.Name, s.Kind, s.Latitude, s.Longitude,
                s.RouteStopId == assignment.PickupStopId, s.RouteStopId == assignment.DropStopId))
            .ToList();

        var trip = await _trips.GetCurrentOrLatestTripAsync(bus.BusId, _clock.Today, ct);
        var tripDto = trip is null ? null : new LiveTripDto(trip.BusTripId, trip.Direction, trip.State, trip.StartedAt, trip.EndedAt);
        var status = StudentStatus(trip, last);

        ParentGpsDto? gps = null;
        EtaDto? eta = null;
        string? etaNote = null;
        if (trip is { IsOpen: true })
        {
            var fix = await _locations.GetLastGoodAsync(trip.BusTripId, ct);
            var age = fix is null ? (double?)null : Math.Max(0, (now - fix.RecordedAt).TotalSeconds);
            var gpsStatus = fix is null ? TripGpsStatus.NoData : age > _locationOptions.StaleSeconds ? TripGpsStatus.Stale : TripGpsStatus.Live;
            gps = new ParentGpsDto(gpsStatus, fix?.Latitude, fix?.Longitude, fix?.AccuracyMeters, fix?.SpeedMps * 3.6, fix?.HeadingDegrees, fix?.RecordedAt, age);

            var target = TargetStop(trip.Direction, status, assignment);
            if (target is null)
                etaNote = null;
            else if (target.Latitude is not double sLat || target.Longitude is not double sLon)
                etaNote = "Arrival time is not available: the school has not set this stop's position.";
            else if (gpsStatus != TripGpsStatus.Live)
                etaNote = "Arrival time is not available: the bus position is not current.";
            else
            {
                var recent = await _locations.GetGoodSinceAsync(trip.BusTripId, now.AddMinutes(-_options.EtaWindowMinutes), ct);
                var minutes = EstimateMinutes(recent, sLat, sLon, out var km);
                if (minutes is int m) eta = new EtaDto(m, Math.Round(km, 1), target.RouteStopId, target.Name);
                else etaNote = "Arrival time is not available yet: not enough recent GPS data.";
            }
        }

        return new BusLiveDto(studentId, student.FullName, true, bus.BusNumber, bus.RegistrationNumber, bus.Route?.RouteName, bus.Driver?.FullName,
            stops, tripDto, gps, eta, etaNote, status, last?.EventType, last?.Timestamp, now);
    }

    private static ParentStudentStatus StudentStatus(BusTrip? trip, JourneyEvent? last)
    {
        if (last?.EventType == JourneyEventType.BusDropoff) return ParentStudentStatus.DroppedOff;
        if (last?.EventType == JourneyEventType.SchoolArrival) return ParentStudentStatus.AtSchool;
        if (trip is { IsOpen: true } && last?.BusTripId == trip.BusTripId && TripService.LeavesStudentOnBus(trip.Direction, last.EventType))
            return ParentStudentStatus.OnBus;
        if (trip is { IsOpen: true } && trip.Direction == TripDirection.ToSchool && last is null) return ParentStudentStatus.WaitingForBus;
        return trip is null ? ParentStudentStatus.NoTripToday : last is null ? ParentStudentStatus.WaitingForBus : ParentStudentStatus.AtSchool;
    }

    /// <summary>The child's own stop that the bus is heading to: pickup before boarding (morning), drop-off while on board (afternoon).</summary>
    private static RouteStop? TargetStop(TripDirection direction, ParentStudentStatus status, StudentBusAssignment a) =>
        direction == TripDirection.ToSchool && status == ParentStudentStatus.WaitingForBus ? a.PickupStop
        : direction == TripDirection.FromSchool && status == ParentStudentStatus.OnBus ? a.DropStop
        : null;

    private int? EstimateMinutes(IReadOnlyList<BusLocationPoint> recent, double stopLat, double stopLon, out double km)
    {
        km = 0;
        if (recent.Count < _options.MinEtaFixes) return null;
        var first = recent[0];
        var lastFix = recent[^1];
        var hours = (lastFix.RecordedAt - first.RecordedAt).TotalHours;
        if (hours <= 0) return null;
        var travelled = 0.0;
        for (var i = 1; i < recent.Count; i++)
            travelled += LocationService.DistanceKm(recent[i - 1].Latitude, recent[i - 1].Longitude, recent[i].Latitude, recent[i].Longitude);
        var speed = Math.Clamp(travelled / hours, _options.MinEtaSpeedKmh, _options.MaxEtaSpeedKmh);
        km = LocationService.DistanceKm(lastFix.Latitude, lastFix.Longitude, stopLat, stopLon) * _options.RoadFactor;
        return (int)Math.Max(1, Math.Ceiling(km / speed * 60));
    }

    // ------------------------------------------------------------------ alerts

    public async Task OnTripStartedAsync(BusTrip trip, CancellationToken ct = default)
    {
        var when = _clock.ToLocal(trip.StartedAt);
        var what = trip.Direction == TripDirection.ToSchool ? "morning trip to school" : "afternoon trip home";
        await NotifyBusAsync(trip, $"Bus {BusNumber(trip)} trip started",
            $"Bus {BusNumber(trip)} started its {what} at {when:t}. You can follow it live in the app.", ct);
    }

    public async Task OnTripEndedAsync(BusTrip trip, CancellationToken ct = default)
    {
        var when = _clock.ToLocal(trip.EndedAt ?? _clock.UtcNow);
        await NotifyBusAsync(trip, $"Bus {BusNumber(trip)} trip ended", $"Bus {BusNumber(trip)} ended its trip at {when:t}.", ct);
    }

    public async Task OnLocationsAsync(BusTrip trip, CancellationToken ct = default)
    {
        if (!trip.IsOpen) return;
        var fix = await _locations.GetLastGoodAsync(trip.BusTripId, ct);
        if (fix is null) return;

        if (trip.GpsInterruptedAt is not null)
        {
            trip.GpsInterruptedAt = null;
            trip.Version++;
            await _trips.SaveChangesAsync(ct);
        }
        if (_clock.UtcNow - fix.RecordedAt > TimeSpan.FromSeconds(_locationOptions.StaleSeconds)) return; // an old fix arriving late

        var roster = await _trips.GetBusRosterAsync(trip.BusId, ct);
        var latest = (await _trips.GetLatestEventsAsync(roster.Select(a => a.StudentId).ToList(), _clock.StartOfDayUtc(trip.ServiceDate), ct))
            .ToDictionary(e => e.StudentId);
        var recent = (IReadOnlyList<BusLocationPoint>?)null;
        foreach (var a in roster)
        {
            latest.TryGetValue(a.StudentId, out var last);
            var status = StudentStatus(trip, last);
            var stop = TargetStop(trip.Direction, status, a);
            if (stop?.Latitude is not double lat || stop.Longitude is not double lon) continue;
            if (LocationService.DistanceKm(fix.Latitude, fix.Longitude, lat, lon) * 1000 > _options.ApproachRadiusMeters) continue;
            if (await _trips.HasAlertAsync(trip.BusTripId, TripAlertKind.ApproachingStop, a.StudentId, stop.RouteStopId, ct)) continue;

            await _trips.AddAlertAsync(new TripAlert
            {
                BusTripId = trip.BusTripId, Kind = TripAlertKind.ApproachingStop, StudentId = a.StudentId, RouteStopId = stop.RouteStopId, CreatedAt = _clock.UtcNow
            }, ct);
            try { await _trips.SaveChangesAsync(ct); }
            catch (ConcurrencyConflictException) { continue; } // another request logged (and sent) it

            recent ??= await _locations.GetGoodSinceAsync(trip.BusTripId, _clock.UtcNow.AddMinutes(-_options.EtaWindowMinutes), ct);
            var minutes = EstimateMinutes(recent, lat, lon, out _);
            var name = a.Student?.FullName ?? "your child";
            await NotifyAsync([a.StudentId], $"Bus {BusNumber(trip)} approaching {stop.Name}",
                $"Bus {BusNumber(trip)} is near {stop.Name}" + (minutes is int m ? $", about {m} min away" : "") +
                (trip.Direction == TripDirection.ToSchool ? $". Please be ready with {name}." : $". {name} will be dropped off there."),
                trip.BusTripId, ct);
        }
    }

    public async Task<int> CheckGpsAsync(CancellationToken ct = default)
    {
        var now = _clock.UtcNow;
        var stale = TimeSpan.FromSeconds(_locationOptions.StaleSeconds);
        var alerted = 0;
        foreach (var trip in await _trips.ListOpenTripsAsync(ct))
        {
            if (trip.GpsInterruptedAt is not null) continue;
            var fix = await _locations.GetLastGoodAsync(trip.BusTripId, ct);
            var since = fix?.RecordedAt ?? trip.StartedAt;
            if (now - since <= stale) continue;

            trip.GpsInterruptedAt = now;
            trip.Version++;
            await _trips.AddAlertAsync(new TripAlert { BusTripId = trip.BusTripId, Kind = TripAlertKind.GpsInterrupted, CreatedAt = now }, ct);
            try { await _trips.SaveChangesAsync(ct); }
            catch (ConcurrencyConflictException) { continue; }

            await NotifyBusAsync(trip, $"Bus {BusNumber(trip)} GPS interrupted",
                fix is null
                    ? $"No GPS position has been received from bus {BusNumber(trip)} since its trip started. The school can see this too."
                    : $"GPS updates from bus {BusNumber(trip)} stopped. Last known position at {_clock.ToLocal(fix.RecordedAt):t}. The school can see this too.",
                ct);
            alerted++;
        }
        return alerted;
    }

    // ------------------------------------------------------------------ helpers

    private static string BusNumber(BusTrip trip) => trip.Bus?.BusNumber ?? $"#{trip.BusId}";

    private async Task NotifyBusAsync(BusTrip trip, string title, string message, CancellationToken ct)
    {
        var roster = await _trips.GetBusRosterAsync(trip.BusId, ct);
        await NotifyAsync(roster.Select(a => a.StudentId), title, message, trip.BusTripId, ct);
    }

    /// <summary>One notification per guardian (a guardian with two children on the bus gets it once).</summary>
    private async Task NotifyAsync(IEnumerable<int> studentIds, string title, string message, int tripId, CancellationToken ct)
    {
        var sent = new Dictionary<int, int>(); // guardian -> first student
        foreach (var studentId in studentIds.Distinct())
            foreach (var link in await _students.GetLinkedGuardiansAsync(studentId, ct))
                sent.TryAdd(link.GuardianId, studentId);
        if (sent.Count == 0) return;
        foreach (var (guardianId, studentId) in sent)
            await _notifications.AddAsync(new Notification
            {
                GuardianId = guardianId, StudentId = studentId, Type = NotificationType.Transport, Title = title, Message = message,
                RelatedEntityType = nameof(BusTrip), RelatedEntityId = tripId, SentAt = _clock.UtcNow
            }, ct);
        await _notifications.SaveChangesAsync(ct);
        foreach (var guardianId in sent.Keys)
            await _push.SendAsync(title, message, guardianId, ct);
    }
}
