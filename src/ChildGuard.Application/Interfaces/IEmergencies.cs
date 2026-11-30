using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Domain.Entities;

namespace ChildGuard.Application.Interfaces;

public interface IEmergencyRepository
{
    Task<BusEmergency?> GetByClientIdAsync(int driverId, string clientReportId, CancellationToken ct = default);
    /// <summary>With bus, driver and trip.</summary>
    Task<BusEmergency?> GetAsync(int emergencyId, CancellationToken ct = default);
    Task<List<BusEmergency>> ListAsync(bool unresolvedOnly, int take, CancellationToken ct = default);
    Task AddAsync(BusEmergency emergency, CancellationToken ct = default);
    /// <summary>Name and email of every active administrator.</summary>
    Task<List<(string Name, string Email)>> GetActiveAdminContactsAsync(CancellationToken ct = default);
    /// <summary>Throws <see cref="ConcurrencyConflictException"/> on a lost race (version token or the unique report id).</summary>
    Task SaveChangesAsync(CancellationToken ct = default);
}

/// <summary>
/// Driver-reported bus emergencies. Reporting alerts every active admin by email at once and the guardians of the
/// students recorded on the bus; the admin web shows a banner until someone acknowledges it.
/// </summary>
public interface IEmergencyService
{
    Task<Result<EmergencyDto>> ReportAsync(int driverId, ReportEmergencyRequest request, CancellationToken ct = default);
    Task<Result<EmergencyDto>> GetForDriverAsync(int driverId, int emergencyId, CancellationToken ct = default);
    Task<List<EmergencyDto>> ListAsync(bool unresolvedOnly, CancellationToken ct = default);
    Task<Result<EmergencyDto>> GetAsync(int emergencyId, CancellationToken ct = default);
    Task<Result<EmergencyDto>> AcknowledgeAsync(int emergencyId, int adminId, CancellationToken ct = default);
    Task<Result<EmergencyDto>> ResolveAsync(int emergencyId, int adminId, ResolveEmergencyRequest request, CancellationToken ct = default);
}
