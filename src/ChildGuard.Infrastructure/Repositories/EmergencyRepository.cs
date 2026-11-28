using ChildGuard.Application.Common;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;
using ChildGuard.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ChildGuard.Infrastructure.Repositories;

public class EmergencyRepository : IEmergencyRepository
{
    private readonly ChildGuardDbContext _db;
    public EmergencyRepository(ChildGuardDbContext db) => _db = db;

    private IQueryable<BusEmergency> Full => _db.BusEmergencies.Include(e => e.Bus).Include(e => e.Driver).Include(e => e.Trip);

    public Task<BusEmergency?> GetByClientIdAsync(int driverId, string clientReportId, CancellationToken ct = default) =>
        Full.FirstOrDefaultAsync(e => e.DriverId == driverId && e.ClientReportId == clientReportId, ct);

    public Task<BusEmergency?> GetAsync(int emergencyId, CancellationToken ct = default) =>
        Full.FirstOrDefaultAsync(e => e.BusEmergencyId == emergencyId, ct);

    public Task<List<BusEmergency>> ListAsync(bool unresolvedOnly, int take, CancellationToken ct = default) =>
        Full.Where(e => !unresolvedOnly || e.Status != EmergencyStatus.Resolved)
            .OrderBy(e => e.Status == EmergencyStatus.Resolved).ThenByDescending(e => e.ReceivedAt).Take(take).ToListAsync(ct);

    public async Task AddAsync(BusEmergency emergency, CancellationToken ct = default) => await _db.BusEmergencies.AddAsync(emergency, ct);

    public async Task<List<(string Name, string Email)>> GetActiveAdminContactsAsync(CancellationToken ct = default) =>
        (await _db.Admins.AsNoTracking().Where(a => a.Status == RecordStatus.Active).Select(a => new { a.FullName, a.Email }).ToListAsync(ct))
        .Select(a => (a.FullName, a.Email)).ToList();

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyConflictException("This emergency was changed at the same moment by someone else.");
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            foreach (var entry in ex.Entries) entry.State = EntityState.Detached;
            throw new ConcurrencyConflictException("This report was saved at the same moment by another request.");
        }
    }
}
