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
    Task<TripHandover?> GetHandoverAsync(int handoverId, CancellationToken ct = default);
    Task<TripHandover?> GetHandoverByScanIdAsync(int tripId, string scanId, CancellationToken ct = default);
    Task<TripHandover?> GetAwaitingHandoverAsync(int tripId, int studentId, CancellationToken ct = default);
    Task<List<TripHandover>> ListHandoversAsync(int tripId, CancellationToken ct = default);
    Task AddHandoverAsync(TripHandover handover, CancellationToken ct = default);

    /// <summary>Throws <see cref="ConcurrencyConflictException"/> when a version token or unique key refused the write.</summary>
    Task SaveChangesAsync(CancellationToken ct = default);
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
