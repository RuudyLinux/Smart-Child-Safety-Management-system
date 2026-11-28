using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Domain.Entities;

namespace ChildGuard.Application.Interfaces;

public interface ITripRepository
{
    /// <summary>Buses whose assigned driver is this driver, with route and route stops.</summary>
    Task<List<Bus>> GetDriverBusesAsync(int driverId, CancellationToken ct = default);
    Task<BusTrip?> GetTripAsync(int tripId, CancellationToken ct = default);
    Task<BusTrip?> GetOpenTripForBusAsync(int busId, CancellationToken ct = default);
    Task<BusTrip?> GetOpenTripForDriverAsync(int driverId, CancellationToken ct = default);
    Task AddTripAsync(BusTrip trip, CancellationToken ct = default);

    /// <summary>Active assignments on the bus with student, pickup and drop stops.</summary>
    Task<List<StudentBusAssignment>> GetBusRosterAsync(int busId, CancellationToken ct = default);
    /// <summary>The latest journey event since <paramref name="sinceUtc"/> for each of the given students.</summary>
    Task<List<JourneyEvent>> GetLatestEventsAsync(IReadOnlyCollection<int> studentIds, DateTime sinceUtc, CancellationToken ct = default);
    /// <summary>Students with at least one journey event recorded on the trip.</summary>
    Task<List<int>> GetTripStudentIdsAsync(int tripId, CancellationToken ct = default);
    Task<bool> HasTripEventAsync(int tripId, int studentId, Domain.Enums.JourneyEventType type, CancellationToken ct = default);

    Task AddDiscrepancyAsync(TripDiscrepancy discrepancy, CancellationToken ct = default);
    Task<List<TripDiscrepancy>> GetDiscrepanciesAsync(int tripId, CancellationToken ct = default);

    Task<RouteStop?> GetStopAsync(int stopId, CancellationToken ct = default);
    /// <summary>The card with this UID, with its student.</summary>
    Task<RfidCard?> GetCardByUidAsync(string cardUid, CancellationToken ct = default);
    Task<RfidCard?> GetCardAsync(int cardId, CancellationToken ct = default);
    /// <summary>The trip's state as stored right now (never a cached copy): the final re-check before a checkpoint.</summary>
    Task<Domain.Enums.TripState?> GetTripStateAsync(int tripId, CancellationToken ct = default);
    /// <summary>The card's status and student as stored right now (never a cached copy).</summary>
    Task<(Domain.Enums.RfidCardStatus Status, int? StudentId)?> GetCardStateAsync(int cardId, CancellationToken ct = default);
    Task<TripHandover?> GetHandoverAsync(int handoverId, CancellationToken ct = default);
    Task<TripHandover?> GetHandoverByScanIdAsync(int tripId, string scanId, CancellationToken ct = default);
    Task<TripHandover?> GetAwaitingHandoverAsync(int tripId, int studentId, CancellationToken ct = default);
    Task<List<TripHandover>> ListHandoversAsync(int tripId, CancellationToken ct = default);
    Task AddHandoverAsync(TripHandover handover, CancellationToken ct = default);

    // ---- admin read side
    /// <summary>Every active bus assignment, with student, bus (and its route) and the pickup and drop stops.</summary>
    Task<List<StudentBusAssignment>> GetActiveAssignmentsAsync(CancellationToken ct = default);
    /// <summary>Trips on a school date, with bus, route and driver.</summary>
    Task<List<BusTrip>> ListTripsAsync(DateOnly serviceDate, CancellationToken ct = default);
    Task<TripDiscrepancy?> GetDiscrepancyAsync(int discrepancyId, CancellationToken ct = default);
    Task<List<TripDiscrepancy>> ListUnresolvedDiscrepanciesAsync(CancellationToken ct = default);

    /// <summary>Throws <see cref="ConcurrencyConflictException"/> when a version token or unique key refused the write.</summary>
    Task SaveChangesAsync(CancellationToken ct = default);
}

/// <summary>
/// One student scan on a trip: RFID first, then (home stops only) a live authorised guardian face, then the server
/// records the checkpoint automatically. The checkpoint is derived from the trip direction and the stop, never chosen
/// by the client. Every attempt, accepted or refused, is kept.
/// </summary>
public interface ITripHandoverService
{
    Task<Result<TripHandoverDto>> ScanAsync(int driverId, int tripId, TripScanRequest request, CancellationToken ct = default);
    Task<Result<LiveChallengeDto>> IssueChallengeAsync(int driverId, int handoverId, CancellationToken ct = default);
    Task<Result<HandoverFaceResultDto>> LiveVerifyAsync(int driverId, int handoverId, LiveVerifyRequest request, CancellationToken ct = default);
    Task<Result<TripHandoverDto>> GetAsync(int driverId, int handoverId, CancellationToken ct = default);
    Task<Result<List<TripHandoverDto>>> ListAsync(int driverId, int tripId, CancellationToken ct = default);
    /// <summary>Admin view of every attempt on a trip (no driver scope: callers must be admins).</summary>
    Task<List<TripHandoverDto>> ListForTripAsync(int tripId, CancellationToken ct = default);
}

/// <summary>Admin side of trips: today's trips, their attempts, safety discrepancies and students whose stops block a handover.</summary>
public interface ITripAdminService
{
    Task<List<AdminTripDto>> ListTripsAsync(DateOnly serviceDate, CancellationToken ct = default);
    Task<Result<AdminTripDto>> GetTripAsync(int tripId, CancellationToken ct = default);
    Task<List<StopIssueDto>> GetStopIssuesAsync(CancellationToken ct = default);
    Task<List<TripDiscrepancyDto>> ListUnresolvedDiscrepanciesAsync(CancellationToken ct = default);
    Task<Result> ResolveDiscrepancyAsync(int discrepancyId, int adminId, ResolveDiscrepancyRequest request, CancellationToken ct = default);
}

/// <summary>Trip lifecycle for the driver app. Every call is scoped to the calling driver.</summary>
public interface ITripService
{
    Task<Result<DriverHomeDto>> GetHomeAsync(int driverId, CancellationToken ct = default);
    Task<Result<TripDto>> StartAsync(int driverId, StartTripRequest request, CancellationToken ct = default);
    Task<Result<TripDto>> PauseAsync(int driverId, int tripId, CancellationToken ct = default);
    Task<Result<TripDto>> ResumeAsync(int driverId, int tripId, CancellationToken ct = default);
    Task<Result<TripDto>> EndAsync(int driverId, int tripId, CancellationToken ct = default);
    Task<Result<TripDto>> GetAsync(int driverId, int tripId, CancellationToken ct = default);
}
