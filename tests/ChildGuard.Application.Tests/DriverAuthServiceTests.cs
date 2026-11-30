using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Services;
using ChildGuard.Application.Tests.Fakes;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Tests;

public class DriverAuthServiceTests
{
    private readonly FakeDriverAccessRepository _repo = new();
    private readonly MutableTimeProvider _time = new(TestClock.DefaultUtc);
    private readonly DriverAuthService _service;
    private readonly Driver _driver;

    public DriverAuthServiceTests()
    {
        _driver = new Driver { DriverId = 7, FullName = "Ravi Kumar", EmployeeCode = "DRV-007", Status = RecordStatus.Active };
        _repo.Drivers.Add(_driver);
        _service = new DriverAuthService(_repo, new FakePasswordHasher(), new FakeDriverTokenIssuer(), new DriverAuthOptions(), _time);
    }

    private async Task<DriverAuthResultDto> ActivateAsync(string password = "Secret123")
    {
        var code = (await _service.IssueActivationCodeAsync(7, adminId: 1)).Value!.Code;
        var result = await _service.ActivateAsync(new DriverActivateRequest("drv-007", code, password, "Pixel"));
        Assert.True(result.Succeeded, result.Error);
        return result.Value!;
    }

    [Fact]
    public async Task IssueCode_EnablesLogin_AndStoresOnlyAHash()
    {
        var code = (await _service.IssueActivationCodeAsync(7, 1)).Value!;

        Assert.True(_driver.LoginEnabled);
        var stored = Assert.Single(_repo.Codes);
        Assert.NotEqual(code.Code, stored.CodeHash);
        Assert.DoesNotContain(code.Code.Replace("-", ""), stored.CodeHash, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(TestClock.DefaultUtc.AddHours(24), code.ExpiresAt);
    }

    [Fact]
    public async Task IssueCode_RefusedForInactiveDriverOrMissingEmployeeCode()
    {
        _driver.Status = RecordStatus.Inactive;
        Assert.False((await _service.IssueActivationCodeAsync(7, 1)).Succeeded);
        _driver.Status = RecordStatus.Active;
        _driver.EmployeeCode = null;
        Assert.False((await _service.IssueActivationCodeAsync(7, 1)).Succeeded);
    }

    [Fact]
    public async Task Activate_SetsPassword_CreatesDevice_ReturnsSecretOnce()
    {
        var auth = await ActivateAsync();

        Assert.Equal("hashed:Secret123", _driver.PasswordHash);
        var device = Assert.Single(_repo.Devices);
        Assert.Equal(auth.DeviceId, device.DriverDeviceId);
        Assert.False(string.IsNullOrEmpty(auth.DeviceSecret));
        Assert.NotEqual(auth.DeviceSecret, device.TokenHash);
        Assert.Equal("driver-7-device-1", auth.Token);
    }

    [Fact]
    public async Task Activate_CodeIsSingleUse()
    {
        var code = (await _service.IssueActivationCodeAsync(7, 1)).Value!.Code;
        Assert.True((await _service.ActivateAsync(new("DRV-007", code, "Secret123", null))).Succeeded);
        Assert.False((await _service.ActivateAsync(new("DRV-007", code, "Secret123", null))).Succeeded);
    }

    [Fact]
    public async Task Activate_RefusedAfterExpiry_OrWhenSuperseded()
    {
        var first = (await _service.IssueActivationCodeAsync(7, 1)).Value!.Code;
        var second = (await _service.IssueActivationCodeAsync(7, 1)).Value!.Code;
        Assert.False((await _service.ActivateAsync(new("DRV-007", first, "Secret123", null))).Succeeded);

        _time.Advance(TimeSpan.FromHours(25));
        Assert.False((await _service.ActivateAsync(new("DRV-007", second, "Secret123", null))).Succeeded);
    }

    [Fact]
    public async Task Activate_RefusedForAnotherDriversCode()
    {
        _repo.Drivers.Add(new Driver { DriverId = 8, FullName = "Other", EmployeeCode = "DRV-008", Status = RecordStatus.Active });
        var code = (await _service.IssueActivationCodeAsync(7, 1)).Value!.Code;
        Assert.False((await _service.ActivateAsync(new("DRV-008", code, "Secret123", null))).Succeeded);
    }

    [Fact]
    public async Task Login_NeedsPasswordAndThisDevicesSecret()
    {
        var auth = await ActivateAsync();

        Assert.True((await _service.LoginAsync(new("DRV-007", "Secret123", auth.DeviceSecret!))).Succeeded);
        Assert.False((await _service.LoginAsync(new("DRV-007", "Wrong123", auth.DeviceSecret!))).Succeeded);
        Assert.False((await _service.LoginAsync(new("DRV-007", "Secret123", "not-the-secret"))).Succeeded);
    }

    [Fact]
    public async Task Login_AnotherDriversDeviceIsRefused()
    {
        var auth = await ActivateAsync();
        _repo.Drivers.Add(new Driver { DriverId = 8, FullName = "Other", EmployeeCode = "DRV-008", Status = RecordStatus.Active, LoginEnabled = true, PasswordHash = "hashed:Secret123" });
        Assert.False((await _service.LoginAsync(new("DRV-008", "Secret123", auth.DeviceSecret!))).Succeeded);
    }

    [Fact]
    public async Task Login_LocksForFifteenMinutesAfterFiveFailures()
    {
        var auth = await ActivateAsync();
        for (var i = 0; i < 5; i++)
            await _service.LoginAsync(new("DRV-007", "Wrong123", auth.DeviceSecret!));

        var locked = await _service.LoginAsync(new("DRV-007", "Secret123", auth.DeviceSecret!));
        Assert.False(locked.Succeeded);
        Assert.Contains("locked", locked.Error, StringComparison.OrdinalIgnoreCase);

        _time.Advance(TimeSpan.FromMinutes(16));
        Assert.True((await _service.LoginAsync(new("DRV-007", "Secret123", auth.DeviceSecret!))).Succeeded);
    }

    [Fact]
    public async Task Login_RefusedWhenDisabledInactiveOrDeviceRevoked()
    {
        var auth = await ActivateAsync();

        await _service.SetLoginEnabledAsync(7, false);
        Assert.False((await _service.LoginAsync(new("DRV-007", "Secret123", auth.DeviceSecret!))).Succeeded);
        Assert.False(await _service.IsSessionValidAsync(7, auth.DeviceId));

        _driver.LoginEnabled = true;
        _driver.Status = RecordStatus.Inactive;
        Assert.False((await _service.LoginAsync(new("DRV-007", "Secret123", auth.DeviceSecret!))).Succeeded);
        Assert.False(await _service.IsSessionValidAsync(7, auth.DeviceId));

        _driver.Status = RecordStatus.Active;
        Assert.True(await _service.IsSessionValidAsync(7, auth.DeviceId));
        Assert.True((await _service.RevokeDeviceAsync(7, auth.DeviceId)).Succeeded);
        Assert.False(await _service.IsSessionValidAsync(7, auth.DeviceId));
        Assert.False((await _service.LoginAsync(new("DRV-007", "Secret123", auth.DeviceSecret!))).Succeeded);
    }

    [Fact]
    public async Task SessionValid_OnlyForOwnDevice()
    {
        var auth = await ActivateAsync();
        Assert.False(await _service.IsSessionValidAsync(8, auth.DeviceId));
        Assert.False((await _service.RevokeDeviceAsync(8, auth.DeviceId)).Succeeded);
    }

    [Fact]
    public async Task Access_ShowsSignInStateAndDevices()
    {
        var before = (await _service.GetAccessAsync(7)).Value!;
        Assert.False(before.LoginEnabled);
        Assert.False(before.Activated);
        Assert.Empty(before.Devices);

        var auth = await ActivateAsync();
        var after = (await _service.GetAccessAsync(7)).Value!;
        Assert.True(after.LoginEnabled);
        Assert.True(after.Activated);
        Assert.Equal(auth.DeviceId, Assert.Single(after.Devices).DeviceId);
        Assert.False((await _service.GetAccessAsync(99)).Succeeded);
    }

    [Fact]
    public async Task ChangePassword_NeedsCurrentPassword()
    {
        await ActivateAsync();
        Assert.False((await _service.ChangePasswordAsync(7, new ChangePasswordRequest("Wrong123", "Newpass123"))).Succeeded);
        Assert.True((await _service.ChangePasswordAsync(7, new ChangePasswordRequest("Secret123", "Newpass123"))).Succeeded);
        Assert.Equal("hashed:Newpass123", _driver.PasswordHash);
    }
}
