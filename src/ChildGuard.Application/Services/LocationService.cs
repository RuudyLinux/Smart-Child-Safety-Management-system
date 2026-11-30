using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Services;

/// <summary>Bus GPS policy (configuration section "Location").</summary>
public sealed class LocationOptions
{
    public int MaxBatch { get; set; } = 100;
    /// <summary>Fixes less precise than this are kept as LowAccuracy and never used as the position.</summary>
    public double MaxAccuracyMeters { get; set; } = 100;
    /// <summary>A fix implying a faster speed from the previous good fix is Suspicious (spoofing or glitch).</summary>
    public double MaxSpeedKmh { get; set; } = 150;
    /// <summary>After this long without a good fix the trip's GPS is Stale.</summary>
    public int StaleSeconds { get; set; } = 120;
    /// <summary>How far a phone clock may run ahead, or a fix precede the trip start.</summary>
    public int ClockToleranceSeconds { get; set; } = 120;
}

/// <summary>
/// Accepts the driver app's GPS fixes for the driver's own open trip and decides which can be trusted. Nothing is
/// dropped silently: every refused fix is reported back by index with a reason, and flagged fixes are stored with
/// their flag. Only Ok fixes are ever the bus's position.
/// </summary>
public class LocationService : ILocationService
{
    private readonly ITripRepository _trips;
    private readonly ILocationRepository _locations;
    private readonly SchoolClock _clock;
    private readonly LocationOptions _options;
    private readonly IParentTrackingService? _parents;

    public LocationService(ITripRepository trips, ILocationRepository locations, SchoolClock clock, LocationOptions options,
        IParentTrackingService? parents = null)
    {
        _parents = parents;
        _trips = trips;
        _locations = locations;
        _clock = clock;
        _options = options;
    }

    public async Task<Result<LocationBatchResultDto>> IngestAsync(int driverId, int tripId, LocationBatchRequest request, CancellationToken ct = default)
    {
        var trip = await _trips.GetTripAsync(tripId, ct);
        if (trip is null || trip.DriverId != driverId) return Result<LocationBatchResultDto>.Failure(TripService.TripNotFound);
        if (!trip.IsOpen) return Result<LocationBatchResultDto>.Failure("This trip has ended. Location is no longer recorded for it.");
        var input = request.Points ?? [];
        if (input.Count == 0 || input.Count > _options.MaxBatch)
            return Result<LocationBatchResultDto>.Failure($"Send between 1 and {_options.MaxBatch} location fixes.");

        var now = _clock.UtcNow;
        var tolerance = TimeSpan.FromSeconds(_options.ClockToleranceSeconds);
        var refused = new List<RefusedPointDto>();
        var valid = new List<(DateTime At, LocationPointInput P)>();
        for (var i = 0; i < input.Count; i++)
        {
            var p = input[i];
            var reason = Invalid(p, out var at, now, trip.StartedAt, tolerance);
            if (reason is null) valid.Add((at, p));
            else refused.Add(new RefusedPointDto(i, reason));
        }

        var duplicates = 0;
        var accepted = new List<BusLocationPoint>();
        if (valid.Count > 0)
        {
            var ordered = valid.OrderBy(v => v.At).ToList();
            var existing = await _locations.GetRecordedTimesAsync(tripId, ordered[0].At, ordered[^1].At, ct);
            var reference = await _locations.GetLastGoodBeforeAsync(tripId, ordered[0].At, ct);
            foreach (var (at, p) in ordered)
            {
                if (!existing.Add(at)) { duplicates++; continue; }
                var point = new BusLocationPoint
                {
                    BusTripId = tripId, BusId = trip.BusId, RecordedAt = at, ReceivedAt = now, Latitude = p.Latitude, Longitude = p.Longitude,
                    AccuracyMeters = p.Accuracy, SpeedMps = p.Speed is >= 0 ? p.Speed : null,
                    HeadingDegrees = p.Heading is >= 0 and < 360 ? p.Heading : null
                };
                point.Flag = p.IsMocked == true ? LocationFlag.Suspicious
                    : p.Accuracy > _options.MaxAccuracyMeters ? LocationFlag.LowAccuracy
                    : reference is not null && SpeedKmh(reference, point) > _options.MaxSpeedKmh ? LocationFlag.Suspicious
                    : LocationFlag.Ok;
                if (point.Flag == LocationFlag.Ok) reference = point;
                accepted.Add(point);
            }
        }

        if (accepted.Count > 0)
        {
            await _locations.AddRangeAsync(accepted, ct);
            try { await _locations.SaveChangesAsync(ct); }
            catch (ConcurrencyConflictException)
            {
                // The same fixes arrived twice at once; the app resends and the second time they count as duplicates.
                return Result<LocationBatchResultDto>.Failure("These fixes were being saved by another request. Send them again.");
            }
            if (_parents is not null && accepted.Any(p => p.Flag == LocationFlag.Ok))
                await _parents.OnLocationsAsync(trip, ct);
        }

        return Result<LocationBatchResultDto>.Success(new LocationBatchResultDto(accepted.Count, duplicates,
            accepted.Count(p => p.Flag != LocationFlag.Ok), refused, await BuildAsync(trip, ct)));
    }

    public async Task<Result<TripLocationDto>> GetForDriverAsync(int driverId, int tripId, CancellationToken ct = default)
    {
        var trip = await _trips.GetTripAsync(tripId, ct);
        return trip is null || trip.DriverId != driverId
            ? Result<TripLocationDto>.Failure(TripService.TripNotFound)
            : Result<TripLocationDto>.Success(await BuildAsync(trip, ct));
    }

    public async Task<Result<TripLocationDto>> GetAsync(int tripId, CancellationToken ct = default)
    {
        var trip = await _trips.GetTripAsync(tripId, ct);
        return trip is null ? Result<TripLocationDto>.Failure(TripService.TripNotFound) : Result<TripLocationDto>.Success(await BuildAsync(trip, ct));
    }

    private async Task<TripLocationDto> BuildAsync(BusTrip trip, CancellationToken ct)
    {
        var last = await _locations.GetLastGoodAsync(trip.BusTripId, ct);
        var (total, suspicious, low) = await _locations.CountAsync(trip.BusTripId, ct);
        double? age = last is null ? null : Math.Max(0, (_clock.UtcNow - last.RecordedAt).TotalSeconds);
        var status = !trip.IsOpen ? TripGpsStatus.Ended
            : last is null ? TripGpsStatus.NoData
            : age > _options.StaleSeconds ? TripGpsStatus.Stale
            : TripGpsStatus.Live;
        return new TripLocationDto(trip.BusTripId, trip.BusId, status,
            last is null ? null : new LocationFixDto(last.Latitude, last.Longitude, last.AccuracyMeters, last.SpeedMps, last.HeadingDegrees, last.RecordedAt, last.ReceivedAt),
            age, total, suspicious, low);
    }

    private static string? Invalid(LocationPointInput p, out DateTime at, DateTime now, DateTime tripStart, TimeSpan tolerance)
    {
        // Millisecond precision: the same fix resent always compares equal.
        var utc = p.RecordedAt.Kind == DateTimeKind.Local ? p.RecordedAt.ToUniversalTime() : DateTime.SpecifyKind(p.RecordedAt, DateTimeKind.Utc);
        at = new DateTime(utc.Ticks - utc.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
        if (!double.IsFinite(p.Latitude) || !double.IsFinite(p.Longitude) || p.Latitude is < -90 or > 90 || p.Longitude is < -180 or > 180)
            return "Coordinates out of range.";
        if (p.Latitude == 0 && p.Longitude == 0) return "Null-island fix (0, 0) refused.";
        if (p.Accuracy is < 0 || (p.Accuracy is double a && !double.IsFinite(a))) return "Accuracy must be a positive number.";
        if (at > now + tolerance) return "Recorded in the future: check the phone's clock.";
        if (at < tripStart - tolerance) return "Recorded before the trip started.";
        return null;
    }

    /// <summary>Great-circle speed between two fixes, km/h.</summary>
    public static double SpeedKmh(BusLocationPoint from, BusLocationPoint to)
    {
        var seconds = Math.Abs((to.RecordedAt - from.RecordedAt).TotalSeconds);
        var km = DistanceKm(from.Latitude, from.Longitude, to.Latitude, to.Longitude);
        return seconds < 0.5 ? (km > 0.05 ? double.PositiveInfinity : 0) : km / (seconds / 3600);
    }

    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371.0088;
        static double Rad(double d) => d * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }
}
