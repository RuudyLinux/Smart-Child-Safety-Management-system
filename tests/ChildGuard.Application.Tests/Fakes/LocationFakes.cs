using ChildGuard.Application.Common;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Tests.Fakes;

internal sealed class FakeLocationRepository : ILocationRepository
{
    public List<BusLocationPoint> Points { get; } = new();
    private readonly List<BusLocationPoint> _pending = new();
    public bool FailNextSave { get; set; }

    public Task<BusLocationPoint?> GetLastGoodBeforeAsync(int tripId, DateTime before, CancellationToken ct = default) =>
        Task.FromResult(Points.Where(p => p.BusTripId == tripId && p.Flag == LocationFlag.Ok && p.RecordedAt < before)
            .OrderByDescending(p => p.RecordedAt).FirstOrDefault());

    public Task<BusLocationPoint?> GetLastGoodAsync(int tripId, CancellationToken ct = default) =>
        Task.FromResult(Points.Where(p => p.BusTripId == tripId && p.Flag == LocationFlag.Ok)
            .OrderByDescending(p => p.RecordedAt).FirstOrDefault());

    public Task<List<BusLocationPoint>> GetGoodSinceAsync(int tripId, DateTime since, CancellationToken ct = default) =>
        Task.FromResult(Points.Where(p => p.BusTripId == tripId && p.Flag == LocationFlag.Ok && p.RecordedAt >= since).OrderBy(p => p.RecordedAt).ToList());

    public Task<HashSet<DateTime>> GetRecordedTimesAsync(int tripId, DateTime from, DateTime to, CancellationToken ct = default) =>
        Task.FromResult(Points.Where(p => p.BusTripId == tripId && p.RecordedAt >= from && p.RecordedAt <= to).Select(p => p.RecordedAt).ToHashSet());

    public Task<(int Total, int Suspicious, int LowAccuracy)> CountAsync(int tripId, CancellationToken ct = default)
    {
        var t = Points.Where(p => p.BusTripId == tripId).ToList();
        return Task.FromResult((t.Count, t.Count(p => p.Flag == LocationFlag.Suspicious), t.Count(p => p.Flag == LocationFlag.LowAccuracy)));
    }

    public Task AddRangeAsync(IEnumerable<BusLocationPoint> points, CancellationToken ct = default)
    {
        _pending.AddRange(points);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct = default)
    {
        if (FailNextSave)
        {
            FailNextSave = false;
            _pending.Clear();
            throw new ConcurrencyConflictException("conflict");
        }
        Points.AddRange(_pending);
        _pending.Clear();
        return Task.CompletedTask;
    }
}
