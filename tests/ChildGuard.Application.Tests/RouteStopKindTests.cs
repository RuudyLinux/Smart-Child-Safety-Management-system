using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Services;
using ChildGuard.Application.Tests.Fakes;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Tests;

/// <summary>Admins mark which stops are school stops (RFID-only on a trip); every other stop stays Regular.</summary>
public class RouteStopKindTests
{
    private static (TransportationService Service, FakeTransportationRepository Repo) Create()
    {
        var repo = new FakeTransportationRepository();
        repo.Routes.Add(new Route { RouteId = 1, RouteName = "North", Status = RecordStatus.Active });
        var (clock, _) = TestClock.Create();
        return (new TransportationService(repo, clock, new TransportOptions()), repo);
    }

    [Fact]
    public async Task AddStop_DefaultsToRegular_AndCanBeSchool()
    {
        var (s, _) = Create();
        Assert.Equal(RouteStopKind.Regular, (await s.AddStopAsync(1, new RouteStopRequest("Oak", null, null, null))).Value!.Kind);
        Assert.Equal(RouteStopKind.School, (await s.AddStopAsync(1, new RouteStopRequest("Gate", null, null, null, RouteStopKind.School))).Value!.Kind);
    }

    [Fact]
    public async Task UpdateStop_KindOmittedKeepsIt_GivenChangesIt()
    {
        var (s, repo) = Create();
        var id = (await s.AddStopAsync(1, new RouteStopRequest("Gate", null, null, null, RouteStopKind.School))).Value!.RouteStopId;

        Assert.True((await s.UpdateStopAsync(1, id, new RouteStopRequest("Main gate", null, null, null))).Succeeded);
        Assert.Equal(RouteStopKind.School, repo.Stops.Single().Kind);

        Assert.True((await s.UpdateStopAsync(1, id, new RouteStopRequest("Main gate", null, null, null, RouteStopKind.Regular))).Succeeded);
        Assert.Equal(RouteStopKind.Regular, repo.Stops.Single().Kind);
    }
}
