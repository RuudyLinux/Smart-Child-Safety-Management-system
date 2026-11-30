using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Domain.Entities;

namespace ChildGuard.Application.Interfaces;

public interface IDriverAccessRepository
{
    Task<Driver?> GetDriverAsync(int driverId, CancellationToken ct = default);
    Task<Driver?> GetDriverByEmployeeCodeAsync(string employeeCode, CancellationToken ct = default);
    Task<DriverActivationCode?> GetActivationCodeByHashAsync(string codeHash, CancellationToken ct = default);
    /// <summary>Codes for the driver that are not used and not superseded (expired ones included).</summary>
    Task<List<DriverActivationCode>> GetOpenActivationCodesAsync(int driverId, CancellationToken ct = default);
    Task AddActivationCodeAsync(DriverActivationCode code, CancellationToken ct = default);
    Task<DriverDevice?> GetDeviceByHashAsync(string tokenHash, CancellationToken ct = default);
    Task<DriverDevice?> GetDeviceAsync(int deviceId, CancellationToken ct = default);
    Task<List<DriverDevice>> ListDevicesAsync(int driverId, CancellationToken ct = default);
    Task AddDeviceAsync(DriverDevice device, CancellationToken ct = default);
    Task<bool> HasPhotoAsync(int driverId, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

/// <summary>The signed-in driver's own record for the app's profile screen. Read-only; admins own every detail.</summary>
public interface IDriverProfileService
{
    Task<Result<DriverProfileDto>> GetAsync(int driverId, CancellationToken ct = default);
}

/// <summary>Issues the signed token for a driver on one activated device.</summary>
public interface IDriverTokenIssuer
{
    (string Token, DateTime ExpiresAtUtc) IssueDriverToken(int driverId, string fullName, int deviceId);
}

/// <summary>
/// Driver app sign-in. Admins enable a driver and issue a single-use activation code; the phone activates with it,
/// sets a password and receives a device secret. Later sign-ins need the employee code, the password and that
/// device secret. A token is accepted only while the driver is active, sign-in is enabled and the device is not revoked.
/// </summary>
public interface IDriverAuthService
{
    Task<Result<DriverActivationCodeDto>> IssueActivationCodeAsync(int driverId, int adminId, CancellationToken ct = default);
    Task<Result> SetLoginEnabledAsync(int driverId, bool enabled, CancellationToken ct = default);
    Task<Result<DriverAuthResultDto>> ActivateAsync(DriverActivateRequest request, CancellationToken ct = default);
    Task<Result<DriverAuthResultDto>> LoginAsync(DriverLoginRequest request, CancellationToken ct = default);
    Task<Result> ChangePasswordAsync(int driverId, ChangePasswordRequest request, CancellationToken ct = default);
    Task<Result<List<DriverDeviceDto>>> ListDevicesAsync(int driverId, CancellationToken ct = default);
    /// <summary>Sign-in switch, whether a phone was ever activated, any lockout, and the devices.</summary>
    Task<Result<DriverAccessDto>> GetAccessAsync(int driverId, CancellationToken ct = default);
    Task<Result> RevokeDeviceAsync(int driverId, int deviceId, CancellationToken ct = default);
    /// <summary>True only when the driver is active, sign-in is enabled and the device belongs to them and is not revoked.</summary>
    Task<bool> IsSessionValidAsync(int driverId, int deviceId, CancellationToken ct = default);
}
