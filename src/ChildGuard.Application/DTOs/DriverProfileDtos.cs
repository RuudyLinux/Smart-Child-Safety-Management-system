namespace ChildGuard.Application.DTOs;

public record DriverProfileAddressDto(
    string? Line1, string? Line2, string? Locality, string? Landmark,
    string? City, string? District, string? State, string? PostalCode, string? Country);

public record DriverProfileBusDto(int BusId, string BusNumber, string? RegistrationNumber, string? RouteName);

/// <summary>The signed-in driver's own record, read-only. Sign-in internals (password, lockout, devices) are never included.</summary>
public record DriverProfileDto(
    int DriverId, string FullName, string? EmployeeCode, string? Phone, string? Email,
    DriverProfileAddressDto? Address,
    string? LicenseNumber, string? LicenseCategory, DateOnly? LicenseExpiresOn, DateOnly? JoinedOn,
    string? EmergencyContactName, string? EmergencyContactPhone,
    bool HasPhoto, List<DriverProfileBusDto> Buses);
