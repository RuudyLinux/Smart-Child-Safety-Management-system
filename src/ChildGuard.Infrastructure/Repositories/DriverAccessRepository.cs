using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ChildGuard.Infrastructure.Repositories;

public class DriverAccessRepository : IDriverAccessRepository
{
    private readonly ChildGuardDbContext _db;
    public DriverAccessRepository(ChildGuardDbContext db) => _db = db;

    public Task<Driver?> GetDriverAsync(int driverId, CancellationToken ct = default) =>
        _db.Drivers.FirstOrDefaultAsync(d => d.DriverId == driverId, ct);

    public Task<Driver?> GetDriverByEmployeeCodeAsync(string employeeCode, CancellationToken ct = default) =>
        _db.Drivers.FirstOrDefaultAsync(d => d.EmployeeCode == employeeCode, ct);

    public Task<DriverActivationCode?> GetActivationCodeByHashAsync(string codeHash, CancellationToken ct = default) =>
        _db.DriverActivationCodes.FirstOrDefaultAsync(c => c.CodeHash == codeHash, ct);

    public Task<List<DriverActivationCode>> GetOpenActivationCodesAsync(int driverId, CancellationToken ct = default) =>
        _db.DriverActivationCodes.Where(c => c.DriverId == driverId && c.UsedAt == null && c.SupersededAt == null).ToListAsync(ct);

    public async Task AddActivationCodeAsync(DriverActivationCode code, CancellationToken ct = default) =>
        await _db.DriverActivationCodes.AddAsync(code, ct);

    public Task<DriverDevice?> GetDeviceByHashAsync(string tokenHash, CancellationToken ct = default) =>
        _db.DriverDevices.FirstOrDefaultAsync(d => d.TokenHash == tokenHash, ct);

    public Task<DriverDevice?> GetDeviceAsync(int deviceId, CancellationToken ct = default) =>
        _db.DriverDevices.FirstOrDefaultAsync(d => d.DriverDeviceId == deviceId, ct);

    public Task<List<DriverDevice>> ListDevicesAsync(int driverId, CancellationToken ct = default) =>
        _db.DriverDevices.Where(d => d.DriverId == driverId).ToListAsync(ct);

    public async Task AddDeviceAsync(DriverDevice device, CancellationToken ct = default) =>
        await _db.DriverDevices.AddAsync(device, ct);

    public Task<bool> HasPhotoAsync(int driverId, CancellationToken ct = default) =>
        _db.DriverPhotos.AnyAsync(p => p.DriverId == driverId, ct);

    public Task SaveChangesAsync(CancellationToken ct = default) => _db.SaveChangesAsync(ct);
}
