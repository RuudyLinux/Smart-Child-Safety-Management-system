using ChildGuard.Application.Common;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Tests.Fakes;

/// <summary>In-memory trips world. Journey events live in the shared <see cref="FakeJourneyRepository"/>.</summary>
internal sealed class FakeTripRepository : ITripRepository
{
    private readonly FakeJourneyRepository _journey;
    public FakeTripRepository(FakeJourneyRepository journey) => _journey = journey;

    public List<Bus> Buses { get; } = new();
    public List<BusTrip> Trips { get; } = new();
    public List<StudentBusAssignment> Assignments { get; } = new();
    public List<RouteStop> Stops { get; } = new();
    public List<TripDiscrepancy> Discrepancies { get; } = new();
    public List<TripHandover> Handovers { get; } = new();

    public Task<List<Bus>> GetDriverBusesAsync(int driverId, CancellationToken ct = default) =>
        Task.FromResult(Buses.Where(b => b.DriverId == driverId).ToList());

    public Task<BusTrip?> GetTripAsync(int tripId, CancellationToken ct = default) =>
        Task.FromResult(Trips.FirstOrDefault(t => t.BusTripId == tripId));

    public Task<BusTrip?> GetOpenTripForBusAsync(int busId, CancellationToken ct = default) =>
        Task.FromResult(Trips.FirstOrDefault(t => t.BusId == busId && t.IsOpen));

    public Task<BusTrip?> GetOpenTripForDriverAsync(int driverId, CancellationToken ct = default) =>
        Task.FromResult(Trips.FirstOrDefault(t => t.DriverId == driverId && t.IsOpen));

    public Task AddTripAsync(BusTrip trip, CancellationToken ct = default)
    {
        trip.BusTripId = Trips.Count + 1;
        trip.Bus ??= Buses.First(b => b.BusId == trip.BusId);
        trip.Route ??= trip.Bus.Route!;
        Trips.Add(trip);
        return Task.CompletedTask;
    }

    public Task<List<StudentBusAssignment>> GetBusRosterAsync(int busId, CancellationToken ct = default) =>
        Task.FromResult(Assignments.Where(a => a.BusId == busId && a.Status == RecordStatus.Active).ToList());

    public Task<List<JourneyEvent>> GetLatestEventsAsync(IReadOnlyCollection<int> studentIds, DateTime sinceUtc, CancellationToken ct = default) =>
        Task.FromResult(_journey.Events.Where(e => studentIds.Contains(e.StudentId) && e.Timestamp >= sinceUtc)
            .GroupBy(e => e.StudentId).Select(g => g.OrderByDescending(e => e.Timestamp).First()).ToList());

    public Task<List<int>> GetTripStudentIdsAsync(int tripId, CancellationToken ct = default) =>
        Task.FromResult(_journey.Events.Where(e => e.BusTripId == tripId).Select(e => e.StudentId).Distinct().ToList());

    public Task<bool> HasTripEventAsync(int tripId, int studentId, JourneyEventType type, CancellationToken ct = default) =>
        Task.FromResult(_journey.Events.Any(e => e.BusTripId == tripId && e.StudentId == studentId && e.EventType == type));

    public Task AddDiscrepancyAsync(TripDiscrepancy discrepancy, CancellationToken ct = default)
    {
        discrepancy.TripDiscrepancyId = Discrepancies.Count + 1;
        Discrepancies.Add(discrepancy);
        return Task.CompletedTask;
    }

    public Task<List<TripDiscrepancy>> GetDiscrepanciesAsync(int tripId, CancellationToken ct = default) =>
        Task.FromResult(Discrepancies.Where(d => d.BusTripId == tripId).ToList());

    public List<RfidCard> Cards { get; } = new();

    public Task<RfidCard?> GetCardByUidAsync(string cardUid, CancellationToken ct = default) =>
        Task.FromResult(Cards.FirstOrDefault(c => string.Equals(c.CardUid, cardUid, StringComparison.OrdinalIgnoreCase)));

    public Task<RfidCard?> GetCardAsync(int cardId, CancellationToken ct = default) =>
        Task.FromResult(Cards.FirstOrDefault(c => c.RfidCardId == cardId));

    public Task<TripState?> GetTripStateAsync(int tripId, CancellationToken ct = default) =>
        Task.FromResult(Trips.FirstOrDefault(t => t.BusTripId == tripId)?.State);

    public Task<(RfidCardStatus Status, int? StudentId)?> GetCardStateAsync(int cardId, CancellationToken ct = default) =>
        Task.FromResult(Cards.FirstOrDefault(c => c.RfidCardId == cardId) is { } c ? ((RfidCardStatus, int?)?)(c.Status, c.StudentId) : null);

    public Task<RouteStop?> GetStopAsync(int stopId, CancellationToken ct = default) =>
        Task.FromResult(Stops.FirstOrDefault(s => s.RouteStopId == stopId));

    public Task<TripHandover?> GetHandoverAsync(int handoverId, CancellationToken ct = default) =>
        Task.FromResult(Handovers.FirstOrDefault(h => h.TripHandoverId == handoverId));

    public Task<TripHandover?> GetHandoverByScanIdAsync(int tripId, string scanId, CancellationToken ct = default) =>
        Task.FromResult(Handovers.FirstOrDefault(h => h.BusTripId == tripId && h.ScanId == scanId));

    public Task<TripHandover?> GetAwaitingHandoverAsync(int tripId, int studentId, CancellationToken ct = default) =>
        Task.FromResult(Handovers.LastOrDefault(h => h.BusTripId == tripId && h.StudentId == studentId && h.State == HandoverState.AwaitingFace));

    public Task<List<TripHandover>> ListHandoversAsync(int tripId, CancellationToken ct = default) =>
        Task.FromResult(Handovers.Where(h => h.BusTripId == tripId).OrderByDescending(h => h.ReceivedAt).ToList());

    public Task AddHandoverAsync(TripHandover handover, CancellationToken ct = default)
    {
        handover.TripHandoverId = Handovers.Count + 1;
        Handovers.Add(handover);
        return Task.CompletedTask;
    }

    public Task<List<StudentBusAssignment>> GetActiveAssignmentsAsync(CancellationToken ct = default) =>
        Task.FromResult(Assignments.Where(a => a.Status == RecordStatus.Active).ToList());

    public Task<List<BusTrip>> ListTripsAsync(DateOnly serviceDate, CancellationToken ct = default) =>
        Task.FromResult(Trips.Where(t => t.ServiceDate == serviceDate).ToList());

    public Task<TripDiscrepancy?> GetDiscrepancyAsync(int discrepancyId, CancellationToken ct = default) =>
        Task.FromResult(Discrepancies.FirstOrDefault(d => d.TripDiscrepancyId == discrepancyId));

    public Task<List<TripDiscrepancy>> ListUnresolvedDiscrepanciesAsync(CancellationToken ct = default) =>
        Task.FromResult(Discrepancies.Where(d => d.ResolvedAt == null).ToList());

    public List<TripAlert> Alerts { get; } = new();

    public Task<List<Bus>> GetAllBusesAsync(CancellationToken ct = default) => Task.FromResult(Buses.ToList());

    public Task<Bus?> GetBusAsync(int busId, CancellationToken ct = default) => Task.FromResult(Buses.FirstOrDefault(b => b.BusId == busId));

    public Task<BusTrip?> GetCurrentOrLatestTripAsync(int busId, DateOnly serviceDate, CancellationToken ct = default) =>
        Task.FromResult(Trips.FirstOrDefault(t => t.BusId == busId && t.IsOpen)
            ?? Trips.Where(t => t.BusId == busId && t.ServiceDate == serviceDate).OrderByDescending(t => t.StartedAt).FirstOrDefault());

    public Task<List<BusTrip>> ListOpenTripsAsync(CancellationToken ct = default) => Task.FromResult(Trips.Where(t => t.IsOpen).ToList());

    public Task<bool> HasAlertAsync(int tripId, TripAlertKind kind, int? studentId, int? stopId, CancellationToken ct = default) =>
        Task.FromResult(Alerts.Any(a => a.BusTripId == tripId && a.Kind == kind && a.StudentId == studentId && a.RouteStopId == stopId));

    public Task AddAlertAsync(TripAlert alert, CancellationToken ct = default)
    {
        Alerts.Add(alert);
        return Task.CompletedTask;
    }

    /// <summary>Set to make the next save fail as a lost race would.</summary>
    public bool FailNextSave { get; set; }

    public Task SaveChangesAsync(CancellationToken ct = default)
    {
        if (FailNextSave)
        {
            FailNextSave = false;
            throw new ConcurrencyConflictException("conflict");
        }
        return Task.CompletedTask;
    }
}

internal sealed class FakeScheduleProvider : ISchoolScheduleProvider
{
    public HashSet<DateOnly> Holidays { get; } = new();

    public Task<SchoolSchedule> GetAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var regular = new SchoolTimingSettings
        {
            WorkingDays = SchoolWeekdays.MondayToFriday, StartTime = new TimeOnly(8, 0), LateArrivalAfter = new TimeOnly(8, 15),
            MissingCheckInAfter = new TimeOnly(9, 0), DismissalTime = new TimeOnly(14, 30), PickupGraceMinutes = 30, AttendanceWindowDays = 30
        };
        var exceptions = Holidays.Select(d => new SchoolCalendarDay { Date = d, DayType = SchoolDayType.Holiday, Title = "Holiday", Status = RecordStatus.Active });
        return Task.FromResult(new SchoolSchedule(regular, exceptions));
    }
}

/// <summary>A bus with a route of three stops (two homes, then school), one driver and two students.</summary>
internal sealed class TripWorld
{
    public const int DriverId = 7;
    public FakeJourneyRepository Journey { get; } = new();
    public FakeTripRepository Trips { get; }
    public FakeScheduleProvider Schedule { get; } = new();
    public Route Route { get; }
    public Bus Bus { get; }
    public RouteStop HomeA { get; }
    public RouteStop HomeB { get; }
    public RouteStop School { get; }
    public Student Asha { get; }
    public Student Ben { get; }

    public TripWorld()
    {
        Trips = new FakeTripRepository(Journey);
        Route = new Route { RouteId = 3, RouteName = "North", Status = RecordStatus.Active };
        HomeA = new RouteStop { RouteStopId = 31, RouteId = 3, Route = Route, Sequence = 1, Name = "Oak Street", Kind = RouteStopKind.Regular };
        HomeB = new RouteStop { RouteStopId = 32, RouteId = 3, Route = Route, Sequence = 2, Name = "Elm Road", Kind = RouteStopKind.Regular };
        School = new RouteStop { RouteStopId = 33, RouteId = 3, Route = Route, Sequence = 3, Name = "School gate", Kind = RouteStopKind.School };
        foreach (var s in new[] { HomeA, HomeB, School }) { Route.Stops.Add(s); Trips.Stops.Add(s); }
        Bus = new Bus { BusId = 5, BusNumber = "B-05", Capacity = 40, DriverId = DriverId, RouteId = 3, Route = Route, Status = BusStatus.Active };
        Trips.Buses.Add(Bus);

        Asha = new Student { StudentId = 101, FullName = "Asha", Grade = "4", Status = RecordStatus.Active };
        Ben = new Student { StudentId = 102, FullName = "Ben", Grade = "5", Status = RecordStatus.Active };
        Assign(Asha, HomeA, HomeA);
        Assign(Ben, HomeB, HomeB);
    }

    public StudentBusAssignment Assign(Student s, RouteStop? pickup, RouteStop? drop)
    {
        var a = new StudentBusAssignment
        {
            Id = s.StudentId, StudentId = s.StudentId, Student = s, BusId = Bus.BusId, Bus = Bus, RouteId = Route.RouteId, Route = Route,
            PickupStopId = pickup?.RouteStopId, PickupStop = pickup, DropStopId = drop?.RouteStopId, DropStop = drop, Status = RecordStatus.Active
        };
        Trips.Assignments.RemoveAll(x => x.StudentId == s.StudentId);
        Trips.Assignments.Add(a);
        Journey.ActiveAssignments[s.StudentId] = a;
        return a;
    }

    public void AddEvent(int studentId, JourneyEventType type, DateTime at, int? tripId = null) =>
        Journey.Events.Add(new JourneyEvent
        {
            JourneyEventId = Journey.Events.Count + 1, StudentId = studentId, EventType = type, Timestamp = at, BusTripId = tripId
        });
}
