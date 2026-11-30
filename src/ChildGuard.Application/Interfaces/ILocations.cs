using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Domain.Entities;

namespace ChildGuard.Application.Interfaces;

public interface ILocationRepository
{
    /// <summary>The newest Ok fix of the trip recorded strictly before <paramref name="before"/>.</summary>
    Task<BusLocationPoint?> GetLastGoodBeforeAsync(int tripId, DateTime before, CancellationToken ct = default);
    Task<BusLocationPoint?> GetLastGoodAsync(int tripId, CancellationToken ct = default);
    /// <summary>Ok fixes of the trip recorded at or after <paramref name="since"/>, oldest first.</summary>
    Task<List<BusLocationPoint>> GetGoodSinceAsync(int tripId, DateTime since, CancellationToken ct = default);
    /// <summary>Recorded times already stored for the trip in [from, to].</summary>
    Task<HashSet<DateTime>> GetRecordedTimesAsync(int tripId, DateTime from, DateTime to, CancellationToken ct = default);
    Task<(int Total, int Suspicious, int LowAccuracy)> CountAsync(int tripId, CancellationToken ct = default);
    Task AddRangeAsync(IEnumerable<BusLocationPoint> points, CancellationToken ct = default);
    /// <summary>Throws <see cref="ConcurrencyConflictException"/> when the unique (trip, time) key refused a row.</summary>
    Task SaveChangesAsync(CancellationToken ct = default);
}

/// <summary>Bus GPS: the driver app's fixes in, the trip's trustworthy current position out.</summary>
public interface ILocationService
{
    Task<Result<LocationBatchResultDto>> IngestAsync(int driverId, int tripId, LocationBatchRequest request, CancellationToken ct = default);
    /// <summary>For the trip's own driver.</summary>
    Task<Result<TripLocationDto>> GetForDriverAsync(int driverId, int tripId, CancellationToken ct = default);
    /// <summary>For admins (no driver scope).</summary>
    Task<Result<TripLocationDto>> GetAsync(int tripId, CancellationToken ct = default);
}
