using ChildGuard.Application.DTOs;
using ChildGuard.Application.Services;
using ChildGuard.Application.Tests.Fakes;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Tests;

public class LocationServiceTests
{
    private readonly TripWorld _w = new();
    private readonly FakeLocationRepository _repo = new();
    private readonly MutableTimeProvider _time;
    private readonly TripService _trips;
    private readonly LocationService _service;
    private int _tripId;

    // Near the school (Surat): 0.001 deg latitude is about 111 m.
    private const double Lat = 21.1702, Lon = 72.8311;

    public LocationServiceTests()
    {
        var (clock, time) = TestClock.Create();
        _time = time;
        _trips = new TripService(_w.Trips, _w.Schedule, clock);
        _service = new LocationService(_w.Trips, _repo, clock, new LocationOptions());
    }

    private async Task<int> Start()
    {
        _tripId = (await _trips.StartAsync(TripWorld.DriverId, new StartTripRequest(TripDirection.ToSchool))).Value!.TripId;
        return _tripId;
    }

    private LocationPointInput P(double secondsAgo, double lat = Lat, double lon = Lon, double? acc = 8) =>
        new(_time.UtcNow.AddSeconds(-secondsAgo), lat, lon, acc, 5, 90);

    private Task<Common.Result<LocationBatchResultDto>> Send(params LocationPointInput[] points) =>
        _service.IngestAsync(TripWorld.DriverId, _tripId, new LocationBatchRequest(points.ToList()));

    [Fact]
    public async Task GoodFixes_AreStored_AndTheNewestIsTheLivePosition()
    {
        await Start();
        _time.Advance(TimeSpan.FromMinutes(1));
        var r = (await Send(P(20), P(10, Lat + 0.0005), P(0, Lat + 0.001))).Value!;

        Assert.Equal(3, r.Accepted);
        Assert.Equal(TripGpsStatus.Live, r.Location.Status);
        Assert.Equal(Lat + 0.001, r.Location.Last!.Latitude, 6);
        Assert.Equal(_time.UtcNow, r.Location.Last.ReceivedAt);
        Assert.All(_repo.Points, p => Assert.Equal(_w.Bus.BusId, p.BusId));
    }

    [Fact]
    public async Task Resent_Fixes_AreNotStoredTwice()
    {
        await Start();
        _time.Advance(TimeSpan.FromMinutes(1));
        var batch = new[] { P(10), P(0, Lat + 0.0002) };
        await Send(batch);
        var again = (await Send(batch.Append(batch[0]).ToArray())).Value!;
        Assert.Equal(0, again.Accepted);
        Assert.Equal(3, again.Duplicates);
        Assert.Equal(2, _repo.Points.Count);
    }

    [Theory]
    [InlineData(91, 72)]
    [InlineData(-91, 72)]
    [InlineData(21, 181)]
    [InlineData(21, -181)]
    [InlineData(double.NaN, 72)]
    public async Task OutOfRangeCoordinates_AreRefused(double lat, double lon)
    {
        await Start();
        var r = (await Send(new LocationPointInput(_time.UtcNow, lat, lon, 5))).Value!;
        Assert.Equal(0, r.Accepted);
        Assert.Equal(0, Assert.Single(r.Refused).Index);
        Assert.Empty(_repo.Points);
    }

    [Fact]
    public async Task FutureAndBeforeTripFixes_AreRefused()
    {
        await Start();
        var r = (await Send(
            new LocationPointInput(_time.UtcNow.AddMinutes(5), Lat, Lon, 5),
            new LocationPointInput(_time.UtcNow.AddMinutes(-10), Lat, Lon, 5),
            P(0))).Value!;
        Assert.Equal(1, r.Accepted);
        Assert.Equal([0, 1], r.Refused.Select(x => x.Index));
    }

    [Fact]
    public async Task LowAccuracy_IsKeptButNeverThePosition()
    {
        await Start();
        _time.Advance(TimeSpan.FromSeconds(30));
        var r = (await Send(P(0, acc: 250))).Value!;
        Assert.Equal(1, r.Flagged);
        Assert.Equal(LocationFlag.LowAccuracy, Assert.Single(_repo.Points).Flag);
        Assert.Equal(TripGpsStatus.NoData, r.Location.Status);
        Assert.Equal(1, r.Location.LowAccuracyPoints);
    }

    [Fact]
    public async Task ImpossibleJump_IsSuspicious_AndTheBusStaysAtTheLastGoodFix()
    {
        await Start();
        _time.Advance(TimeSpan.FromMinutes(1));
        // 10 s later and about 11 km away: about 4000 km/h.
        var r = (await Send(P(10), P(0, Lat + 0.1))).Value!;
        Assert.Equal(1, r.Flagged);
        Assert.Equal(LocationFlag.Suspicious, _repo.Points.Single(p => p.Latitude > Lat + 0.05).Flag);
        Assert.Equal(Lat, r.Location.Last!.Latitude, 6);
        Assert.Equal(1, r.Location.SuspiciousPoints);
    }

    [Fact]
    public async Task JumpCheck_UsesTheLastGoodFixFromAnEarlierBatch()
    {
        await Start();
        _time.Advance(TimeSpan.FromMinutes(1));
        await Send(P(0));
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(1, (await Send(P(0, Lat + 0.1))).Value!.Flagged);
        _time.Advance(TimeSpan.FromSeconds(10));
        // Normal driving from the last GOOD fix, not from the suspicious one.
        Assert.Equal(0, (await Send(P(0, Lat + 0.0003))).Value!.Flagged);
    }

    [Fact]
    public async Task MockProviderFix_IsSuspicious()
    {
        await Start();
        _time.Advance(TimeSpan.FromSeconds(30));
        var r = (await Send(new LocationPointInput(_time.UtcNow, Lat, Lon, 5, 5, 90, IsMocked: true))).Value!;
        Assert.Equal(LocationFlag.Suspicious, Assert.Single(_repo.Points).Flag);
        Assert.Equal(TripGpsStatus.NoData, r.Location.Status);
    }

    [Fact]
    public async Task NormalBusSpeed_IsNotSuspicious()
    {
        await Start();
        _time.Advance(TimeSpan.FromMinutes(1));
        // About 111 m in 10 s: 40 km/h.
        Assert.Equal(0, (await Send(P(10), P(0, Lat + 0.001))).Value!.Flagged);
    }

    [Fact]
    public async Task Status_GoesStaleWhenFixesStop()
    {
        await Start();
        _time.Advance(TimeSpan.FromMinutes(1));
        await Send(P(0));
        _time.Advance(TimeSpan.FromSeconds(121));
        var s = (await _service.GetAsync(_tripId)).Value!;
        Assert.Equal(TripGpsStatus.Stale, s.Status);
        Assert.True(s.AgeSeconds > 120);
    }

    [Fact]
    public async Task PausedTrip_StillTracks_EndedTripRefuses()
    {
        await Start();
        await _trips.PauseAsync(TripWorld.DriverId, _tripId);
        _time.Advance(TimeSpan.FromSeconds(30));
        Assert.True((await Send(P(0))).Succeeded);

        await _trips.EndAsync(TripWorld.DriverId, _tripId);
        _time.Advance(TimeSpan.FromSeconds(30));
        Assert.False((await Send(P(0))).Succeeded);
        Assert.Equal(TripGpsStatus.Ended, (await _service.GetAsync(_tripId)).Value!.Status);
    }

    [Fact]
    public async Task AnotherDriversTrip_IsNotFound()
    {
        await Start();
        var r = await _service.IngestAsync(8, _tripId, new LocationBatchRequest([P(0)]));
        Assert.False(r.Succeeded);
        Assert.Equal(TripService.TripNotFound, r.Error);
        Assert.False((await _service.GetForDriverAsync(8, _tripId)).Succeeded);
    }

    [Fact]
    public async Task BatchSize_IsLimited()
    {
        await Start();
        Assert.False((await Send()).Succeeded);
        Assert.False((await Send(Enumerable.Range(0, 101).Select(i => P(i * 0.5)).ToArray())).Succeeded);
    }

    [Fact]
    public async Task LostRace_IsReportedForRetry()
    {
        await Start();
        _repo.FailNextSave = true;
        Assert.False((await Send(P(0))).Succeeded);
        Assert.True((await Send(P(0))).Succeeded);
    }

    [Fact]
    public async Task NoFixYet_IsNoData()
    {
        await Start();
        Assert.Equal(TripGpsStatus.NoData, (await _service.GetForDriverAsync(TripWorld.DriverId, _tripId)).Value!.Status);
    }
}
