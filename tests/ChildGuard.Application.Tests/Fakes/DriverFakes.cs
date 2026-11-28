using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;

namespace ChildGuard.Application.Tests.Fakes;

internal sealed class FakeDriverAccessRepository : IDriverAccessRepository
{
    public List<Driver> Drivers { get; } = new();
    public List<DriverActivationCode> Codes { get; } = new();
    public List<DriverDevice> Devices { get; } = new();

    public Task<Driver?> GetDriverAsync(int driverId, CancellationToken ct = default) =>
        Task.FromResult(Drivers.FirstOrDefault(d => d.DriverId == driverId));

    public Task<Driver?> GetDriverByEmployeeCodeAsync(string employeeCode, CancellationToken ct = default) =>
        Task.FromResult(Drivers.FirstOrDefault(d => string.Equals(d.EmployeeCode, employeeCode, StringComparison.OrdinalIgnoreCase)));

    public Task<DriverActivationCode?> GetActivationCodeByHashAsync(string codeHash, CancellationToken ct = default) =>
        Task.FromResult(Codes.FirstOrDefault(c => c.CodeHash == codeHash));

    public Task<List<DriverActivationCode>> GetOpenActivationCodesAsync(int driverId, CancellationToken ct = default) =>
        Task.FromResult(Codes.Where(c => c.DriverId == driverId && c.UsedAt is null && c.SupersededAt is null).ToList());

    public Task AddActivationCodeAsync(DriverActivationCode code, CancellationToken ct = default)
    {
        code.DriverActivationCodeId = Codes.Count + 1;
        Codes.Add(code);
        return Task.CompletedTask;
    }

    public Task<DriverDevice?> GetDeviceByHashAsync(string tokenHash, CancellationToken ct = default) =>
        Task.FromResult(Devices.FirstOrDefault(d => d.TokenHash == tokenHash));

    public Task<DriverDevice?> GetDeviceAsync(int deviceId, CancellationToken ct = default) =>
        Task.FromResult(Devices.FirstOrDefault(d => d.DriverDeviceId == deviceId));

    public Task<List<DriverDevice>> ListDevicesAsync(int driverId, CancellationToken ct = default) =>
        Task.FromResult(Devices.Where(d => d.DriverId == driverId).ToList());

    public Task AddDeviceAsync(DriverDevice device, CancellationToken ct = default)
    {
        device.DriverDeviceId = Devices.Count + 1;
        Devices.Add(device);
        return Task.CompletedTask;
    }

    public List<int> DriversWithPhoto { get; } = new();

    public Task<bool> HasPhotoAsync(int driverId, CancellationToken ct = default) =>
        Task.FromResult(DriversWithPhoto.Contains(driverId));

    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
}

internal sealed class FakeDriverTokenIssuer : IDriverTokenIssuer
{
    public (string Token, DateTime ExpiresAtUtc) IssueDriverToken(int driverId, string fullName, int deviceId) =>
        ($"driver-{driverId}-device-{deviceId}", DateTime.UtcNow.AddHours(12));
}
