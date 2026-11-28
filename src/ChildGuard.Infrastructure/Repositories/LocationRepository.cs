using ChildGuard.Application.Common;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;
using ChildGuard.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ChildGuard.Infrastructure.Repositories;

public class LocationRepository : ILocationRepository
{
    private readonly ChildGuardDbContext _db;
    public LocationRepository(ChildGuardDbContext db) => _db = db;

    public Task<BusLocationPoint?> GetLastGoodBeforeAsync(int tripId, DateTime before, CancellationToken ct = default) =>
        _db.BusLocationPoints.AsNoTracking()
            .Where(p => p.BusTripId == tripId && p.Flag == LocationFlag.Ok && p.RecordedAt < before)
            .OrderByDescending(p => p.RecordedAt).FirstOrDefaultAsync(ct);

    public Task<BusLocationPoint?> GetLastGoodAsync(int tripId, CancellationToken ct = default) =>
        _db.BusLocationPoints.AsNoTracking()
            .Where(p => p.BusTripId == tripId && p.Flag == LocationFlag.Ok)
            .OrderByDescending(p => p.RecordedAt).FirstOrDefaultAsync(ct);

    public Task<List<BusLocationPoint>> GetGoodSinceAsync(int tripId, DateTime since, CancellationToken ct = default) =>
        _db.BusLocationPoints.AsNoTracking()
            .Where(p => p.BusTripId == tripId && p.Flag == LocationFlag.Ok && p.RecordedAt >= since)
            .OrderBy(p => p.RecordedAt).ToListAsync(ct);

    public async Task<HashSet<DateTime>> GetRecordedTimesAsync(int tripId, DateTime from, DateTime to, CancellationToken ct = default) =>
        (await _db.BusLocationPoints.AsNoTracking()
            .Where(p => p.BusTripId == tripId && p.RecordedAt >= from && p.RecordedAt <= to)
            .Select(p => p.RecordedAt).ToListAsync(ct))
        .Select(t => DateTime.SpecifyKind(t, DateTimeKind.Utc)).ToHashSet();

    public async Task<(int Total, int Suspicious, int LowAccuracy)> CountAsync(int tripId, CancellationToken ct = default)
    {
        var counts = await _db.BusLocationPoints.AsNoTracking().Where(p => p.BusTripId == tripId)
            .GroupBy(p => p.Flag).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct);
        int N(LocationFlag f) => counts.FirstOrDefault(c => c.Key == f)?.N ?? 0;
        return (counts.Sum(c => c.N), N(LocationFlag.Suspicious), N(LocationFlag.LowAccuracy));
    }

    public Task AddRangeAsync(IEnumerable<BusLocationPoint> points, CancellationToken ct = default) =>
        _db.BusLocationPoints.AddRangeAsync(points, ct);

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            foreach (var entry in _db.ChangeTracker.Entries<BusLocationPoint>().Where(e => e.State == EntityState.Added).ToList())
                entry.State = EntityState.Detached;
            throw new ConcurrencyConflictException("These fixes were saved at the same moment by another request.");
        }
    }
}
