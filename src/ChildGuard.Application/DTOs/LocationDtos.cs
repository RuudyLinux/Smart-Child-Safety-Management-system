using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.DTOs;

/// <param name="RecordedAt">When the phone took the fix (UTC, ISO 8601).</param>
/// <param name="IsMocked">The phone reported the fix as coming from a mock-location provider (Android).</param>
public record LocationPointInput(DateTime RecordedAt, double Latitude, double Longitude,
    double? Accuracy = null, double? Speed = null, double? Heading = null, bool? IsMocked = null);

public record LocationBatchRequest(List<LocationPointInput> Points);

public record RefusedPointDto(int Index, string Reason);

public record LocationFixDto(double Latitude, double Longitude, double? AccuracyMeters, double? SpeedMps, double? HeadingDegrees,
    DateTime RecordedAt, DateTime ReceivedAt);

/// <summary>The trip's GPS as it can be trusted: only Ok fixes count as the position.</summary>
public record TripLocationDto(int TripId, int BusId, TripGpsStatus Status, LocationFixDto? Last, double? AgeSeconds,
    int TotalPoints, int SuspiciousPoints, int LowAccuracyPoints);

public record LocationBatchResultDto(int Accepted, int Duplicates, int Flagged, List<RefusedPointDto> Refused, TripLocationDto Location);
