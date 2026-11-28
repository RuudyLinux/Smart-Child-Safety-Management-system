using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.DTOs;

/// <summary>The live fleet: every bus that is in service or has an open trip, with its trip, GPS and on-board count.</summary>
public record FleetDashboardDto(DateTime GeneratedAt, FleetTotalsDto Totals, List<FleetBusDto> Buses, List<FleetEmergencyDto> OpenEmergencies);

public record FleetTotalsDto(int Buses, int ActiveTrips, int PausedTrips, int GpsLive, int GpsStale, int GpsNoData,
    int StudentsOnBoard, int OpenEmergencies, int UnresolvedDiscrepancies);

public record FleetBusDto(
    int BusId, string BusNumber, string? RegistrationNumber, BusStatus BusStatus, int Capacity,
    int? DriverId, string? DriverName, string? DriverPhone, int? RouteId, string? RouteName,
    int AssignedStudents, FleetTripDto? Trip, FleetGpsDto? Gps, int? OpenEmergencyId, EmergencyType? OpenEmergencyType);

/// <param name="OnBoard">Students whose latest checkpoint on this trip leaves them on the bus.</param>
/// <param name="Completed">Students whose trip is done: arrived at school (morning) or dropped off (afternoon).</param>
public record FleetTripDto(int TripId, TripDirection Direction, TripState State, DateTime StartedAt,
    int OnBoard, int Completed, int Refused, int AwaitingFace);

public record FleetGpsDto(TripGpsStatus Status, double? Latitude, double? Longitude, double? AccuracyMeters, double? SpeedKmh,
    double? HeadingDegrees, DateTime? RecordedAt, double? AgeSeconds, int SuspiciousPoints);

public record FleetEmergencyDto(int EmergencyId, EmergencyType Type, EmergencyStatus Status, int BusId, string BusNumber,
    string DriverName, DateTime ReceivedAt, double? Latitude, double? Longitude);
