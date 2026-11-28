using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Services;

/// <summary>
/// Whether a student's assigned home stops can be used on a trip along <c>routeId</c>. Home pickup and drop-off happen
/// only at the student's own active stop on that route, and never at a school stop. Returns a reason in words, or null.
/// Shared by the driver roster, the scan pipeline and the admin "stop issues" list so they always agree.
/// </summary>
public static class StopAssignmentRules
{
    public const string MissingPickup = "No pickup stop is assigned.";
    public const string MissingDrop = "No drop-off stop is assigned.";

    public static string? PickupIssue(StudentBusAssignment assignment, int? routeId) =>
        Issue(assignment.PickupStopId, assignment.PickupStop, routeId, "pickup", MissingPickup);

    public static string? DropIssue(StudentBusAssignment assignment, int? routeId) =>
        Issue(assignment.DropStopId, assignment.DropStop, routeId, "drop-off", MissingDrop);

    private static string? Issue(int? stopId, RouteStop? stop, int? routeId, string what, string missing)
    {
        if (stopId is null || stop is null) return missing;
        if (stop.Status != RecordStatus.Active) return $"The {what} stop \"{stop.Name}\" is inactive.";
        if (routeId is null || stop.RouteId != routeId) return $"The {what} stop \"{stop.Name}\" is not on the bus's route.";
        if (stop.Kind == RouteStopKind.School) return $"The {what} stop \"{stop.Name}\" is a school stop. Assign the student's home stop.";
        return null;
    }
}
