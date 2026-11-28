namespace ChildGuard.Application.Common;

/// <summary>School transport policy (configuration section "Transport").</summary>
public sealed class TransportOptions
{
    /// <summary>
    /// When false (the default) a student's assignment always uses the bus's own route.
    /// A school whose buses serve more than one route can set it to true; the chosen route
    /// must then exist and be active.
    /// </summary>
    public bool AllowRouteOverride { get; set; }

    /// <summary>
    /// When true (the default, fail-closed) Bus Boarding and Bus Drop-off can only be recorded by a driver in the driver
    /// app, with RFID plus a live authorised guardian face at the student's stop. The fixed scanner endpoint then refuses
    /// those two checkpoints; school-gate arrival and departure scans are unaffected.
    /// </summary>
    public bool RequireDriverVerification { get; set; } = true;
}
