using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ChildGuard.Api.IntegrationTests.Infrastructure;
using ChildGuard.Application.DTOs;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Api.IntegrationTests;

/// <summary>The driver's own read-only profile: record, buses, photo. Never any sign-in internals.</summary>
public class DriverProfileApiTests : IClassFixture<DriverVerificationFactory>
{
    private readonly DriverVerificationFactory _api;
    public DriverProfileApiTests(DriverVerificationFactory api) => _api = api;

    private sealed record World(int DriverId, string EmployeeCode, string? BusNumber);

    private static int _n;

    private async Task<World> ArrangeAsync(bool withBus = true)
    {
        var n = Interlocked.Increment(ref _n);
        await using var db = _api.NewDb();
        var driver = new Driver
        {
            FullName = $"Profile Driver {n}", EmployeeCode = $"PRF-{n}-{Guid.NewGuid():N}"[..20], Status = RecordStatus.Active,
            Phone = "9000000001", LicenseNumber = "GJ01-2020", LicenseExpiresOn = new DateOnly(2027, 1, 31)
        };
        db.Add(driver);
        string? busNumber = null;
        if (withBus)
        {
            var route = new Route { RouteName = $"PRoute {n} {Guid.NewGuid():N}"[..30], Status = RecordStatus.Active };
            var bus = new Bus { BusNumber = $"PB-{n}-{Guid.NewGuid():N}"[..20], Capacity = 30, Driver = driver, Route = route, Status = BusStatus.Active };
            db.AddRange(route, bus);
            busNumber = bus.BusNumber;
        }
        await db.SaveChangesAsync();
        return new World(driver.DriverId, driver.EmployeeCode!, busNumber);
    }

    private async Task<HttpClient> SignInDriverAsync(World w)
    {
        var admin = await _api.AdminClientAsync();
        var code = await admin.PostAsync($"/api/transport-ops/drivers/{w.DriverId}/activation-code", null);
        code.EnsureSuccessStatusCode();
        var activation = (await code.Content.ReadFromJsonAsync<DriverActivationCodeDto>(Json.Options))!;

        var anon = _api.CreateClient();
        var activated = await anon.PostAsJsonAsync("/api/driver/auth/activate",
            new DriverActivateRequest(w.EmployeeCode, activation.Code, "Driver123", "Test phone"), Json.Options);
        activated.EnsureSuccessStatusCode();
        var auth = (await activated.Content.ReadFromJsonAsync<DriverAuthResultDto>(Json.Options))!;
        var client = _api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return client;
    }

    private static ByteArrayContent Png()
    {
        var data = new byte[2048];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(data, 0);
        var file = new ByteArrayContent(data);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return file;
    }

    [Fact]
    public async Task Profile_ReturnsOwnRecordAndBus()
    {
        var w = await ArrangeAsync();
        var driver = await SignInDriverAsync(w);

        var response = await driver.GetAsync("/api/driver/profile");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = (await response.Content.ReadFromJsonAsync<DriverProfileDto>(Json.Options))!;

        Assert.Equal(w.DriverId, profile.DriverId);
        Assert.StartsWith("Profile Driver ", profile.FullName);
        Assert.Equal(w.EmployeeCode, profile.EmployeeCode);
        Assert.Equal("9000000001", profile.Phone);
        Assert.Equal("GJ01-2020", profile.LicenseNumber);
        Assert.Equal(new DateOnly(2027, 1, 31), profile.LicenseExpiresOn);
        var bus = Assert.Single(profile.Buses);
        Assert.Equal(w.BusNumber, bus.BusNumber);
        Assert.False(profile.HasPhoto);
    }

    [Fact]
    public async Task Profile_JsonHasNoSecrets()
    {
        var driver = await SignInDriverAsync(await ArrangeAsync());
        var raw = await (await driver.GetAsync("/api/driver/profile")).Content.ReadAsStringAsync();
        foreach (var secret in new[] { "passwordHash", "failedLoginCount", "lockedUntil", "devices" })
            Assert.DoesNotContain(secret, raw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Profile_WithoutBus_StillLoads()
    {
        var driver = await SignInDriverAsync(await ArrangeAsync(withBus: false));
        var response = await driver.GetAsync("/api/driver/profile");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = (await response.Content.ReadFromJsonAsync<DriverProfileDto>(Json.Options))!;
        Assert.Empty(profile.Buses);
    }

    [Fact]
    public async Task ProfilePhoto_404WhenNone_ImageWhenSet()
    {
        var w = await ArrangeAsync();
        var driver = await SignInDriverAsync(w);
        Assert.Equal(HttpStatusCode.NotFound, (await driver.GetAsync("/api/driver/profile/photo")).StatusCode);

        var admin = await _api.AdminClientAsync();
        using var form = new MultipartFormDataContent { { Png(), "file", "photo.png" } };
        var upload = await admin.PostAsync($"/api/transportation/drivers/{w.DriverId}/photo", form);
        Assert.True(upload.IsSuccessStatusCode, await upload.Content.ReadAsStringAsync());

        var photo = await driver.GetAsync("/api/driver/profile/photo");
        Assert.Equal(HttpStatusCode.OK, photo.StatusCode);
        Assert.StartsWith("image/", photo.Content.Headers.ContentType!.MediaType);
        var profile = (await (await driver.GetAsync("/api/driver/profile")).Content.ReadFromJsonAsync<DriverProfileDto>(Json.Options))!;
        Assert.True(profile.HasPhoto);
    }

    [Fact]
    public async Task Profile_OtherRolesRefused()
    {
        var admin = await _api.AdminClientAsync();
        var child = await _api.NewChildAsync();
        var guardian = _api.GuardianClient(child.GuardianId);
        foreach (var client in new[] { admin, guardian })
            foreach (var path in new[] { "/api/driver/profile", "/api/driver/profile/photo" })
            {
                var status = (await client.GetAsync(path)).StatusCode;
                Assert.True(status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"{path} -> {status}");
            }
    }
}
