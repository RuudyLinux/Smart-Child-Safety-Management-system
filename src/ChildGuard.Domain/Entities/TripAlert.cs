using ChildGuard.Domain.Enums;

namespace ChildGuard.Domain.Entities;

/// <summary>
/// Record that a parent alert was sent for a trip, so the same alert is never sent twice (an approach alert once per
/// trip, student and stop; a GPS-interruption alert once per interruption). Never deleted.
/// </summary>
public class TripAlert
{
    public int TripAlertId { get; set; }
    public int BusTripId { get; set; }
    public BusTrip Trip { get; set; } = default!;
    public TripAlertKind Kind { get; set; }
    public int? StudentId { get; set; }
    public int? RouteStopId { get; set; }
    public DateTime CreatedAt { get; set; }
}
