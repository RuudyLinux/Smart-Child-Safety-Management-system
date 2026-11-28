using ChildGuard.Domain.Enums;

namespace ChildGuard.Domain.Entities;

/// <summary>
/// One run of a bus along its route, opened and closed by the bus's driver. Scans are accepted only while Active.
/// Ending a trip never marks anyone as having left the bus: a student still on board becomes a TripDiscrepancy.
/// </summary>
public class BusTrip
{
    public int BusTripId { get; set; }
    public int BusId { get; set; }
    public Bus Bus { get; set; } = default!;
    /// <summary>The bus's route when the trip started; later route edits do not change it.</summary>
    public int RouteId { get; set; }
    public Route Route { get; set; } = default!;
    public int DriverId { get; set; }
    public Driver Driver { get; set; } = default!;
    public TripDirection Direction { get; set; }
    /// <summary>School-local date the trip runs on (SchoolClock).</summary>
    public DateOnly ServiceDate { get; set; }
    public TripState State { get; set; } = TripState.Active;
    public DateTime StartedAt { get; set; }
    public DateTime? PausedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    /// <summary>Students the records still showed on board when the trip ended.</summary>
    public int OnboardAtEnd { get; set; }
    /// <summary>Set when guardians were told the bus GPS stopped; cleared by the next good fix.</summary>
    public DateTime? GpsInterruptedAt { get; set; }

    /// <summary>Database-computed: BusId while Active or Paused, else null. Unique: one open trip per bus.</summary>
    public int? OpenBusKey { get; private set; }
    /// <summary>Database-computed: DriverId while Active or Paused, else null. Unique: one open trip per driver.</summary>
    public int? OpenDriverKey { get; private set; }

    /// <summary>App-managed concurrency token, bumped on every state change.</summary>
    public uint Version { get; set; }

    public bool IsOpen => State is TripState.Active or TripState.Paused;
}
