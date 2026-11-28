using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.DTOs;

public record StartTripRequest(TripDirection Direction, int? BusId = null);

public record TripStopDto(int StopId, int Sequence, string Name, string? Address, RouteStopKind Kind,
    TimeOnly? PickupTime, TimeOnly? DropTime, double? Latitude = null, double? Longitude = null);

/// <summary>
/// One student on the bus as the driver sees it. StopIssue explains, in words, why the student cannot be handed over
/// at a home stop (no stop assigned, stop inactive or not on the route); null when the assignment is usable.
/// </summary>
public record RosterStudentDto(int StudentId, string FullName, string? Grade,
    int? PickupStopId, string? PickupStopName, int? DropStopId, string? DropStopName,
    string? PickupStopIssue, string? DropStopIssue, JourneyEventType? LastEventToday, bool OnBus);

public record DriverBusDto(int BusId, string BusNumber, string? RegistrationNumber, int Capacity,
    int? RouteId, string? RouteName, List<TripStopDto> Stops, List<RosterStudentDto> Roster);

public record TripDiscrepancyDto(int DiscrepancyId, int StudentId, string StudentName, TripDiscrepancyKind Kind,
    DateTime CreatedAt, DateTime? ResolvedAt, string? Resolution, int TripId = 0, int? ResolvedByAdminId = null);

public record TripDto(int TripId, int BusId, string BusNumber, int RouteId, string? RouteName, int DriverId,
    TripDirection Direction, TripState State, DateOnly ServiceDate, DateTime StartedAt, DateTime? PausedAt, DateTime? EndedAt,
    int OnboardAtEnd, List<TripDiscrepancyDto> Discrepancies);

public record AdminTripDto(TripDto Trip, string DriverName, string? DriverEmployeeCode, int Authorized, int Rejected, int AwaitingFace);

/// <summary>A student whose pickup or drop-off stop cannot be used for a home handover, and why (null = fine).</summary>
public record StopIssueDto(int StudentId, string StudentName, string? Grade, int BusId, string BusNumber, string? RouteName,
    string? PickupStopName, string? PickupIssue, string? DropStopName, string? DropIssue);

public record ResolveDiscrepancyRequest(string Resolution);

public record DriverHomeDto(int DriverId, string FullName, string? EmployeeCode, List<DriverBusDto> Buses, TripDto? OpenTrip);
