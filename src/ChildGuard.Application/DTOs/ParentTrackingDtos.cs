using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.DTOs;

/// <summary>
/// What a guardian sees of their own child's bus. The live position is included only while that bus has an open trip;
/// nothing about other students is ever included.
/// </summary>
public record BusLiveDto(
    int StudentId, string StudentName, bool HasBus, string? BusNumber, string? RegistrationNumber, string? RouteName, string? DriverName,
    List<LiveStopDto> Stops, LiveTripDto? Trip, ParentGpsDto? Gps, EtaDto? Eta, string? EtaNote,
    ParentStudentStatus StudentStatus, JourneyEventType? LastEventToday, DateTime? LastEventAt, DateTime ServerTime);

public record LiveStopDto(int StopId, int Sequence, string Name, RouteStopKind Kind, double? Latitude, double? Longitude, bool IsPickup, bool IsDrop);

public record LiveTripDto(int TripId, TripDirection Direction, TripState State, DateTime StartedAt, DateTime? EndedAt);

public record ParentGpsDto(TripGpsStatus Status, double? Latitude, double? Longitude, double? AccuracyMeters, double? SpeedKmh,
    double? HeadingDegrees, DateTime? RecordedAt, double? AgeSeconds);

/// <summary>An estimate, not a promise: straight-line distance times a road factor over recent average speed.</summary>
public record EtaDto(int Minutes, double DistanceKm, int StopId, string StopName);

public enum ParentStudentStatus
{
    NoTripToday = 0,
    WaitingForBus = 1,
    OnBus = 2,
    AtSchool = 3,
    DroppedOff = 4
}
