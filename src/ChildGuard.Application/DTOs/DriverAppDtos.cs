namespace ChildGuard.Application.DTOs;

/// <summary>Shown once to the admin; only a hash is stored.</summary>
public record DriverActivationCodeDto(string Code, DateTime ExpiresAt);

public record DriverActivateRequest(string EmployeeCode, string ActivationCode, string NewPassword, string? DeviceLabel);

public record DriverLoginRequest(string EmployeeCode, string Password, string DeviceSecret);

/// <summary>DeviceSecret is returned only on activation; the app keeps it in secure storage.</summary>
public record DriverAuthResultDto(string Token, DateTime ExpiresAt, int DriverId, string FullName, int DeviceId, string? DeviceSecret);

public record DriverAccessDto(int DriverId, bool LoginEnabled, bool Activated, DateTime? LockedUntil, List<DriverDeviceDto> Devices);

public record DriverDeviceDto(int DeviceId, string? Label, DateTime CreatedAt, DateTime LastUsedAt, DateTime? RevokedAt);
