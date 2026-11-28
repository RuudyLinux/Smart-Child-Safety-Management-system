using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Interfaces;

namespace ChildGuard.Application.Services;

public class DriverProfileService : IDriverProfileService
{
    private readonly IDriverAccessRepository _drivers;
    private readonly ITripRepository _trips;

    public DriverProfileService(IDriverAccessRepository drivers, ITripRepository trips)
    {
        _drivers = drivers;
        _trips = trips;
    }

    public async Task<Result<DriverProfileDto>> GetAsync(int driverId, CancellationToken ct = default)
    {
        var driver = await _drivers.GetDriverAsync(driverId, ct);
        if (driver is null) return Result<DriverProfileDto>.Failure("Driver not found.");

        var buses = (await _trips.GetDriverBusesAsync(driverId, ct))
            .OrderBy(b => b.BusNumber, StringComparer.OrdinalIgnoreCase)
            .Select(b => new DriverProfileBusDto(b.BusId, b.BusNumber, b.RegistrationNumber, b.Route?.RouteName))
            .ToList();
        var a = driver.Address;
        var address = a is null ? null : new DriverProfileAddressDto(
            a.Line1, a.Line2, a.Locality, a.Landmark, a.City, a.District, a.State, a.PostalCode, a.Country);

        return Result<DriverProfileDto>.Success(new DriverProfileDto(
            driver.DriverId, driver.FullName, driver.EmployeeCode, driver.Phone, driver.Email, address,
            driver.LicenseNumber, driver.LicenseCategory, driver.LicenseExpiresOn, driver.JoinedOn,
            driver.EmergencyContactName, driver.EmergencyContactPhone,
            await _drivers.HasPhotoAsync(driverId, ct), buses));
    }
}
