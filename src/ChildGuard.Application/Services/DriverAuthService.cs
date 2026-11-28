using System.Security.Cryptography;
using System.Text;
using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Services;

/// <summary>Driver app sign-in policy (configuration section "DriverAuth").</summary>
public sealed class DriverAuthOptions
{
    public int ActivationCodeHours { get; set; } = 24;
    public int MaxFailedLogins { get; set; } = 5;
    public int LockoutMinutes { get; set; } = 15;
}

/// <summary>
/// Driver app sign-in (see <see cref="IDriverAuthService"/>). Codes and device secrets are random, shown once and
/// stored only as SHA-256. Every refusal returns the same message so a caller cannot tell which part was wrong.
/// </summary>
public class DriverAuthService : IDriverAuthService
{
    public const string SignInFailedMessage = "Employee code, password or device not recognised.";
    public const string ActivationFailedMessage = "That activation code is not valid. Ask the school office for a new one.";
    public const string LockedMessage = "Too many failed sign-ins. This account is locked; try again in a few minutes.";

    // No 0/O/1/I: codes are read out and typed on a phone.
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly IDriverAccessRepository _repo;
    private readonly IPasswordHasherService _hasher;
    private readonly IDriverTokenIssuer _tokens;
    private readonly DriverAuthOptions _options;
    private readonly TimeProvider _time;
    private readonly IAuditTrail _audit;

    public DriverAuthService(IDriverAccessRepository repo, IPasswordHasherService hasher, IDriverTokenIssuer tokens,
        DriverAuthOptions options, TimeProvider time, IAuditTrail? audit = null)
    {
        _repo = repo;
        _hasher = hasher;
        _tokens = tokens;
        _options = options;
        _time = time;
        _audit = audit ?? NullAuditTrail.Instance;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    // ------------------------------------------------------------------ admin side

    public async Task<Result<DriverActivationCodeDto>> IssueActivationCodeAsync(int driverId, int adminId, CancellationToken ct = default)
    {
        var driver = await _repo.GetDriverAsync(driverId, ct);
        if (driver is null) return Result<DriverActivationCodeDto>.Failure("Driver not found.");
        if (driver.Status != RecordStatus.Active) return Result<DriverActivationCodeDto>.Failure("This driver is not active.");
        if (string.IsNullOrWhiteSpace(driver.EmployeeCode))
            return Result<DriverActivationCodeDto>.Failure("Give this driver an employee code first: it is their sign-in name.");

        var now = Now;
        foreach (var open in await _repo.GetOpenActivationCodesAsync(driverId, ct))
            open.SupersededAt = now;

        var code = NewCode();
        var entry = new DriverActivationCode
        {
            DriverId = driverId, CodeHash = HashCode(code), CreatedAt = now,
            ExpiresAt = now.AddHours(_options.ActivationCodeHours), CreatedByAdminId = adminId
        };
        await _repo.AddActivationCodeAsync(entry, ct);
        driver.LoginEnabled = true;
        _audit.Record(new AuditEvent("DriverActivationCodeIssued", "Driver", driverId, $"Activation code issued for {driver.FullName}")
        { ActorAdminId = adminId });
        await _repo.SaveChangesAsync(ct);
        return Result<DriverActivationCodeDto>.Success(new DriverActivationCodeDto(code, entry.ExpiresAt));
    }

    public async Task<Result> SetLoginEnabledAsync(int driverId, bool enabled, CancellationToken ct = default)
    {
        var driver = await _repo.GetDriverAsync(driverId, ct);
        if (driver is null) return Result.Failure("Driver not found.");
        driver.LoginEnabled = enabled;
        if (!enabled)
        {
            foreach (var open in await _repo.GetOpenActivationCodesAsync(driverId, ct))
                open.SupersededAt = Now;
        }
        _audit.Record(new AuditEvent(enabled ? "DriverLoginEnabled" : "DriverLoginDisabled", "Driver", driverId,
            $"Driver app sign-in {(enabled ? "enabled" : "disabled")} for {driver.FullName}"));
        await _repo.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<List<DriverDeviceDto>>> ListDevicesAsync(int driverId, CancellationToken ct = default)
    {
        if (await _repo.GetDriverAsync(driverId, ct) is null) return Result<List<DriverDeviceDto>>.Failure("Driver not found.");
        var devices = await _repo.ListDevicesAsync(driverId, ct);
        return Result<List<DriverDeviceDto>>.Success(devices.OrderByDescending(d => d.CreatedAt)
            .Select(d => new DriverDeviceDto(d.DriverDeviceId, d.Label, d.CreatedAt, d.LastUsedAt, d.RevokedAt)).ToList());
    }

    public async Task<Result<DriverAccessDto>> GetAccessAsync(int driverId, CancellationToken ct = default)
    {
        var driver = await _repo.GetDriverAsync(driverId, ct);
        if (driver is null) return Result<DriverAccessDto>.Failure("Driver not found.");
        var devices = (await ListDevicesAsync(driverId, ct)).Value!;
        return Result<DriverAccessDto>.Success(new DriverAccessDto(driverId, driver.LoginEnabled, driver.PasswordHash is not null,
            driver.LockedUntil > Now ? driver.LockedUntil : null, devices));
    }

    public async Task<Result> RevokeDeviceAsync(int driverId, int deviceId, CancellationToken ct = default)
    {
        var device = await _repo.GetDeviceAsync(deviceId, ct);
        if (device is null || device.DriverId != driverId) return Result.Failure("Device not found.");
        if (device.RevokedAt is null)
        {
            device.RevokedAt = Now;
            _audit.Record(new AuditEvent("DriverDeviceRevoked", "Driver", driverId, $"Driver device {deviceId} revoked"));
            await _repo.SaveChangesAsync(ct);
        }
        return Result.Success();
    }

    // ------------------------------------------------------------------ driver side

    public async Task<Result<DriverAuthResultDto>> ActivateAsync(DriverActivateRequest request, CancellationToken ct = default)
    {
        var driver = await _repo.GetDriverByEmployeeCodeAsync(request.EmployeeCode.Trim(), ct);
        var code = await _repo.GetActivationCodeByHashAsync(HashCode(request.ActivationCode), ct);
        var now = Now;
        if (driver is null || code is null || code.DriverId != driver.DriverId || code.UsedAt is not null
            || code.SupersededAt is not null || now > code.ExpiresAt || !CanSignIn(driver))
        {
            await _audit.RecordNowAsync(new AuditEvent("DriverActivationRefused", "Driver", driver?.DriverId, "Driver app activation refused"), ct);
            return Result<DriverAuthResultDto>.Failure(ActivationFailedMessage);
        }

        code.UsedAt = now;
        driver.PasswordHash = _hasher.Hash(request.NewPassword);
        driver.FailedLoginCount = 0;
        driver.LockedUntil = null;
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var device = new DriverDevice
        {
            DriverId = driver.DriverId, TokenHash = Sha256Hex(secret), Label = Trim(request.DeviceLabel, 100),
            CreatedAt = now, LastUsedAt = now
        };
        await _repo.AddDeviceAsync(device, ct);
        await _audit.SaveWithAuditAsync(_repo.SaveChangesAsync,
            () => new AuditEvent("DriverDeviceActivated", "Driver", driver.DriverId, $"{driver.FullName} activated a phone (device {device.DriverDeviceId})"), ct);

        var (token, expires) = _tokens.IssueDriverToken(driver.DriverId, driver.FullName, device.DriverDeviceId);
        return Result<DriverAuthResultDto>.Success(new DriverAuthResultDto(token, expires, driver.DriverId, driver.FullName, device.DriverDeviceId, secret));
    }

    public async Task<Result<DriverAuthResultDto>> LoginAsync(DriverLoginRequest request, CancellationToken ct = default)
    {
        var driver = await _repo.GetDriverByEmployeeCodeAsync(request.EmployeeCode.Trim(), ct);
        var now = Now;
        if (driver is null || !CanSignIn(driver) || driver.PasswordHash is null)
            return Result<DriverAuthResultDto>.Failure(SignInFailedMessage);
        if (driver.LockedUntil is DateTime until && until > now)
            return Result<DriverAuthResultDto>.Failure(LockedMessage);

        var device = await _repo.GetDeviceByHashAsync(Sha256Hex(request.DeviceSecret ?? ""), ct);
        var ok = _hasher.Verify(driver.PasswordHash, request.Password)
                 && device is not null && device.DriverId == driver.DriverId && device.IsActive;
        if (!ok)
        {
            driver.FailedLoginCount++;
            if (driver.FailedLoginCount >= _options.MaxFailedLogins)
            {
                driver.LockedUntil = now.AddMinutes(_options.LockoutMinutes);
                driver.FailedLoginCount = 0;
            }
            _audit.Record(new AuditEvent("DriverSignInRefused", "Driver", driver.DriverId, $"Driver app sign-in refused for {driver.FullName}"));
            await _repo.SaveChangesAsync(ct);
            return Result<DriverAuthResultDto>.Failure(driver.LockedUntil > now ? LockedMessage : SignInFailedMessage);
        }

        driver.FailedLoginCount = 0;
        driver.LockedUntil = null;
        device!.LastUsedAt = now;
        await _repo.SaveChangesAsync(ct);
        var (token, expires) = _tokens.IssueDriverToken(driver.DriverId, driver.FullName, device.DriverDeviceId);
        return Result<DriverAuthResultDto>.Success(new DriverAuthResultDto(token, expires, driver.DriverId, driver.FullName, device.DriverDeviceId, null));
    }

    public async Task<Result> ChangePasswordAsync(int driverId, ChangePasswordRequest request, CancellationToken ct = default)
    {
        var driver = await _repo.GetDriverAsync(driverId, ct);
        if (driver?.PasswordHash is null || !_hasher.Verify(driver.PasswordHash, request.CurrentPassword))
            return Result.Failure("Current password is incorrect.");
        driver.PasswordHash = _hasher.Hash(request.NewPassword);
        _audit.Record(new AuditEvent("DriverPasswordChanged", "Driver", driverId, $"{driver.FullName} changed their password"));
        await _repo.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<bool> IsSessionValidAsync(int driverId, int deviceId, CancellationToken ct = default)
    {
        var driver = await _repo.GetDriverAsync(driverId, ct);
        if (driver is null || !CanSignIn(driver)) return false;
        var device = await _repo.GetDeviceAsync(deviceId, ct);
        return device is not null && device.DriverId == driverId && device.IsActive;
    }

    // ------------------------------------------------------------------ helpers

    private static bool CanSignIn(Driver d) => d.Status == RecordStatus.Active && d.LoginEnabled;

    private static string NewCode()
    {
        Span<char> chars = stackalloc char[10];
        for (var i = 0; i < chars.Length; i++) chars[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        return $"{chars[..5]}-{chars[5..]}";
    }

    /// <summary>Codes are compared case- and dash-insensitively.</summary>
    private static string HashCode(string code) =>
        Sha256Hex(new string((code ?? "").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray()));

    private static string Sha256Hex(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    private static string? Trim(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];
}
