using ChildGuard.Application.Common;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;
using ChildGuard.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ChildGuard.Infrastructure.Repositories;

public class TripRepository : ITripRepository
{
    private readonly ChildGuardDbContext _db;
    public TripRepository(ChildGuardDbContext db) => _db = db;

    public Task<List<Bus>> GetDriverBusesAsync(int driverId, CancellationToken ct = default) =>
        _db.Buses.Include(b => b.Driver).Include(b => b.Route).ThenInclude(r => r!.Stops)
            .Where(b => b.DriverId == driverId).ToListAsync(ct);

    public Task<BusTrip?> GetTripAsync(int tripId, CancellationToken ct = default) =>
        _db.BusTrips.Include(t => t.Bus).Include(t => t.Route).Include(t => t.Driver).FirstOrDefaultAsync(t => t.BusTripId == tripId, ct);

    public Task<BusTrip?> GetOpenTripForBusAsync(int busId, CancellationToken ct = default) =>
        _db.BusTrips.Include(t => t.Bus).Include(t => t.Route)
            .FirstOrDefaultAsync(t => t.BusId == busId && (t.State == TripState.Active || t.State == TripState.Paused), ct);

    public Task<BusTrip?> GetOpenTripForDriverAsync(int driverId, CancellationToken ct = default) =>
        _db.BusTrips.Include(t => t.Bus).Include(t => t.Route)
            .FirstOrDefaultAsync(t => t.DriverId == driverId && (t.State == TripState.Active || t.State == TripState.Paused), ct);

    public async Task AddTripAsync(BusTrip trip, CancellationToken ct = default) => await _db.BusTrips.AddAsync(trip, ct);

    public Task<List<StudentBusAssignment>> GetBusRosterAsync(int busId, CancellationToken ct = default) =>
        _db.StudentBusAssignments.Include(a => a.Student).Include(a => a.PickupStop).Include(a => a.DropStop)
            .Where(a => a.BusId == busId && a.Status == RecordStatus.Active && a.Student.Status == RecordStatus.Active)
            .ToListAsync(ct);

    public async Task<List<JourneyEvent>> GetLatestEventsAsync(IReadOnlyCollection<int> studentIds, DateTime sinceUtc, CancellationToken ct = default)
    {
        if (studentIds.Count == 0) return [];
        // One school day of events for one bus: small, so the newest-per-student pick happens in memory.
        var events = await _db.JourneyEvents.AsNoTracking()
            .Where(e => studentIds.Contains(e.StudentId) && e.Timestamp >= sinceUtc && e.Status == RecordStatus.Active)
            .ToListAsync(ct);
        return events.GroupBy(e => e.StudentId)
            .Select(g => g.OrderByDescending(e => e.Timestamp).ThenByDescending(e => e.JourneyEventId).First()).ToList();
    }

    public Task<List<int>> GetTripStudentIdsAsync(int tripId, CancellationToken ct = default) =>
        _db.JourneyEvents.Where(e => e.BusTripId == tripId).Select(e => e.StudentId).Distinct().ToListAsync(ct);

    public Task<bool> HasTripEventAsync(int tripId, int studentId, JourneyEventType type, CancellationToken ct = default) =>
        _db.JourneyEvents.AnyAsync(e => e.BusTripId == tripId && e.StudentId == studentId && e.EventType == type && e.Status == RecordStatus.Active, ct);

    public async Task AddDiscrepancyAsync(TripDiscrepancy discrepancy, CancellationToken ct = default) =>
        await _db.TripDiscrepancies.AddAsync(discrepancy, ct);

    public Task<List<TripDiscrepancy>> GetDiscrepanciesAsync(int tripId, CancellationToken ct = default) =>
        _db.TripDiscrepancies.Include(d => d.Student).Where(d => d.BusTripId == tripId)
            .OrderBy(d => d.TripDiscrepancyId).ToListAsync(ct);

    public Task<RouteStop?> GetStopAsync(int stopId, CancellationToken ct = default) =>
        _db.RouteStops.FirstOrDefaultAsync(s => s.RouteStopId == stopId, ct);

    public Task<RfidCard?> GetCardByUidAsync(string cardUid, CancellationToken ct = default) =>
        _db.RfidCards.Include(c => c.Student).FirstOrDefaultAsync(c => c.CardUid == cardUid, ct);

    public Task<RfidCard?> GetCardAsync(int cardId, CancellationToken ct = default) =>
        _db.RfidCards.FirstOrDefaultAsync(c => c.RfidCardId == cardId, ct);

    public async Task<TripState?> GetTripStateAsync(int tripId, CancellationToken ct = default) =>
        await _db.BusTrips.AsNoTracking().Where(t => t.BusTripId == tripId).Select(t => (TripState?)t.State).FirstOrDefaultAsync(ct);

    public async Task<(RfidCardStatus Status, int? StudentId)?> GetCardStateAsync(int cardId, CancellationToken ct = default)
    {
        var row = await _db.RfidCards.AsNoTracking().Where(c => c.RfidCardId == cardId)
            .Select(c => new { c.Status, c.StudentId }).FirstOrDefaultAsync(ct);
        return row is null ? null : (row.Status, row.StudentId);
    }

    private IQueryable<TripHandover> Handovers =>
        _db.TripHandovers.Include(h => h.Stop).Include(h => h.Student).Include(h => h.JourneyEvent);

    public Task<TripHandover?> GetHandoverAsync(int handoverId, CancellationToken ct = default) =>
        Handovers.FirstOrDefaultAsync(h => h.TripHandoverId == handoverId, ct);

    public Task<TripHandover?> GetHandoverByScanIdAsync(int tripId, string scanId, CancellationToken ct = default) =>
        Handovers.FirstOrDefaultAsync(h => h.BusTripId == tripId && h.ScanId == scanId, ct);

    public Task<TripHandover?> GetAwaitingHandoverAsync(int tripId, int studentId, CancellationToken ct = default) =>
        Handovers.Where(h => h.BusTripId == tripId && h.StudentId == studentId && h.State == HandoverState.AwaitingFace)
            .OrderByDescending(h => h.ReceivedAt).FirstOrDefaultAsync(ct);

    public Task<List<TripHandover>> ListHandoversAsync(int tripId, CancellationToken ct = default) =>
        Handovers.Where(h => h.BusTripId == tripId).OrderByDescending(h => h.ReceivedAt).ThenByDescending(h => h.TripHandoverId).ToListAsync(ct);

    public async Task AddHandoverAsync(TripHandover handover, CancellationToken ct = default) =>
        await _db.TripHandovers.AddAsync(handover, ct);

    public Task<List<StudentBusAssignment>> GetActiveAssignmentsAsync(CancellationToken ct = default) =>
        _db.StudentBusAssignments.Include(a => a.Student).Include(a => a.Bus).ThenInclude(b => b.Route)
            .Include(a => a.PickupStop).Include(a => a.DropStop)
            .Where(a => a.Status == RecordStatus.Active && a.Student.Status == RecordStatus.Active)
            .ToListAsync(ct);

    public Task<List<BusTrip>> ListTripsAsync(DateOnly serviceDate, CancellationToken ct = default) =>
        _db.BusTrips.Include(t => t.Bus).Include(t => t.Route).Include(t => t.Driver)
            .Where(t => t.ServiceDate == serviceDate).ToListAsync(ct);

    public Task<TripDiscrepancy?> GetDiscrepancyAsync(int discrepancyId, CancellationToken ct = default) =>
        _db.TripDiscrepancies.Include(d => d.Student).FirstOrDefaultAsync(d => d.TripDiscrepancyId == discrepancyId, ct);

    public Task<List<TripDiscrepancy>> ListUnresolvedDiscrepanciesAsync(CancellationToken ct = default) =>
        _db.TripDiscrepancies.Include(d => d.Student).Where(d => d.ResolvedAt == null).ToListAsync(ct);

    public Task<List<Bus>> GetAllBusesAsync(CancellationToken ct = default) =>
        _db.Buses.AsNoTracking().Include(b => b.Driver).Include(b => b.Route).ToListAsync(ct);

    public Task<Bus?> GetBusAsync(int busId, CancellationToken ct = default) =>
        _db.Buses.Include(b => b.Driver).Include(b => b.Route).ThenInclude(r => r!.Stops).FirstOrDefaultAsync(b => b.BusId == busId, ct);

    public async Task<BusTrip?> GetCurrentOrLatestTripAsync(int busId, DateOnly serviceDate, CancellationToken ct = default) =>
        await GetOpenTripForBusAsync(busId, ct)
        ?? await _db.BusTrips.Include(t => t.Bus).Include(t => t.Route)
            .Where(t => t.BusId == busId && t.ServiceDate == serviceDate).OrderByDescending(t => t.StartedAt).FirstOrDefaultAsync(ct);

    public Task<List<BusTrip>> ListOpenTripsAsync(CancellationToken ct = default) =>
        _db.BusTrips.Include(t => t.Bus).Where(t => t.State == TripState.Active || t.State == TripState.Paused).ToListAsync(ct);

    public Task<bool> HasAlertAsync(int tripId, TripAlertKind kind, int? studentId, int? stopId, CancellationToken ct = default) =>
        _db.TripAlerts.AnyAsync(a => a.BusTripId == tripId && a.Kind == kind && a.StudentId == studentId && a.RouteStopId == stopId, ct);

    public async Task AddAlertAsync(TripAlert alert, CancellationToken ct = default) => await _db.TripAlerts.AddAsync(alert, ct);

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyConflictException("This record was changed at the same moment by someone else.");
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            // A unique key (one open trip per bus or driver, one scan id per trip) refused the write: a lost race.
            foreach (var entry in ex.Entries) entry.State = EntityState.Detached;
            throw new ConcurrencyConflictException("That was recorded at the same moment by another request.");
        }
    }
}
