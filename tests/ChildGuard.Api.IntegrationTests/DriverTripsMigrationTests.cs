using ChildGuard.Api.IntegrationTests.Infrastructure;
using ChildGuard.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ChildGuard.Api.IntegrationTests;

/// <summary>The DriverTrips migration on a database that already holds route stops (MySQL or PostgreSQL).</summary>
public class DriverTripsMigrationTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _api;
    public DriverTripsMigrationTests(ApiFactory api) => _api = api;

    [Fact]
    public async Task ExistingRouteStops_BecomeRegularStops()
    {
        await using var db = _api.NewDb();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("SchoolTimeManagement");

        // Written at the previous schema, with each engine's identifier quoting.
        var q = db.Database.IsNpgsql() ? "\"" : "`";
        string Q(string name) => q + name + q;
        var routeName = "Legacy " + Guid.NewGuid().ToString("N")[..8];
        await db.Database.ExecuteSqlRawAsync(
            $"INSERT INTO {Q("Routes")} ({Q("RouteName")}, {Q("Status")}, {Q("CreatedAt")}) VALUES ({{0}}, 1, CURRENT_TIMESTAMP)", routeName);
        await db.Database.ExecuteSqlRawAsync(
            $"INSERT INTO {Q("RouteStops")} ({Q("RouteId")}, {Q("Sequence")}, {Q("Name")}, {Q("Status")}, {Q("CreatedAt")}) " +
            $"SELECT {Q("RouteId")}, 1, 'Legacy stop', 1, CURRENT_TIMESTAMP FROM {Q("Routes")} WHERE {Q("RouteName")} = {{0}}", routeName);

        await migrator.MigrateAsync();

        await using var after = _api.NewDb();
        var stop = await after.RouteStops.AsNoTracking().SingleAsync(s => s.Route.RouteName == routeName);
        Assert.Equal(RouteStopKind.Regular, stop.Kind);
    }
}
