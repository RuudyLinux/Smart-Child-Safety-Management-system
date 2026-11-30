using ChildGuard.Api.Security;
using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Interfaces;
using ChildGuard.Application.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ChildGuard.Api.Controllers;

/// <summary>Driver app sign-in. Activation and sign-in are anonymous and rate limited like every other sign-in.</summary>
[ApiController]
[Route("api/driver/auth")]
public class DriverAuthController : ControllerBase
{
    private readonly IDriverAuthService _auth;
    public DriverAuthController(IDriverAuthService auth) => _auth = auth;

    /// <summary>First sign-in on a phone: employee code + the admin's one-time code + a new password. Returns the device secret once.</summary>
    [HttpPost("activate")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Activate(DriverActivateRequest request, [FromServices] IValidator<DriverActivateRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        var result = await _auth.ActivateAsync(request, ct);
        return result.Succeeded ? Ok(result.Value) : Unauthorized(new { message = result.Error });
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Login(DriverLoginRequest request, [FromServices] IValidator<DriverLoginRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        var result = await _auth.LoginAsync(request, ct);
        return result.Succeeded ? Ok(result.Value) : Unauthorized(new { message = result.Error });
    }

    [HttpPost("change-password")]
    [Authorize(Policy = "DriverOnly")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, [FromServices] IValidator<ChangePasswordRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        var result = await _auth.ChangePasswordAsync(this.GetUserId(), request, ct);
        return result.Succeeded ? NoContent() : BadRequest(new { message = result.Error });
    }
}

/// <summary>
/// The driver's own bus, trips and handovers. Everything is scoped to the signed-in driver: another driver's trip or
/// handover is reported as not found. Scans and face checks are judged entirely on the server.
/// </summary>
[ApiController]
[Route("api/driver")]
[Authorize(Policy = "DriverOnly")]
public class DriverController : ControllerBase
{
    private readonly ITripService _trips;
    private readonly ITripHandoverService _handovers;
    private readonly ILocationService _locations;

    public DriverController(ITripService trips, ITripHandoverService handovers, ILocationService locations)
    {
        _trips = trips;
        _handovers = handovers;
        _locations = locations;
    }

    /// <summary>A batch of real GPS fixes from the phone (1-100). Refused fixes come back by index with a reason.</summary>
    [HttpPost("trips/{tripId:int}/locations")]
    [EnableRateLimiting(RateLimitPolicies.Location)]
    [RequestSizeLimit(64 * 1024)]
    public async Task<IActionResult> Locations(int tripId, LocationBatchRequest request, [FromServices] IValidator<LocationBatchRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return FromResult(await _locations.IngestAsync(this.GetUserId(), tripId, request, ct));
    }

    /// <summary>Emergency / SOS. Alerts every administrator at once; a resend with the same clientReportId returns the original.</summary>
    [HttpPost("emergencies")]
    [EnableRateLimiting(RateLimitPolicies.Emergency)]
    public async Task<IActionResult> ReportEmergency(ReportEmergencyRequest request, [FromServices] IEmergencyService emergencies, CancellationToken ct)
    {
        var result = await emergencies.ReportAsync(this.GetUserId(), request, ct);
        return result.Succeeded ? Ok(result.Value) : BadRequest(new { message = result.Error });
    }

    [HttpGet("emergencies/{emergencyId:int}")]
    public async Task<IActionResult> Emergency(int emergencyId, [FromServices] IEmergencyService emergencies, CancellationToken ct)
    {
        var result = await emergencies.GetForDriverAsync(this.GetUserId(), emergencyId, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { message = result.Error });
    }

    [HttpGet("trips/{tripId:int}/location")]
    public async Task<IActionResult> Location(int tripId, CancellationToken ct) =>
        FromResult(await _locations.GetForDriverAsync(this.GetUserId(), tripId, ct));

    [HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken ct) => FromResult(await _trips.GetHomeAsync(this.GetUserId(), ct));

    /// <summary>The driver's own record and buses. Read-only: only admins change these details.</summary>
    [HttpGet("profile")]
    public async Task<IActionResult> Profile([FromServices] IDriverProfileService profiles, CancellationToken ct)
    {
        var result = await profiles.GetAsync(this.GetUserId(), ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { message = result.Error });
    }

    [HttpGet("profile/photo")]
    public async Task<IActionResult> ProfilePhoto([FromServices] IPhotoService photos, CancellationToken ct)
    {
        var result = await photos.GetDriverPhotoAsync(this.GetUserId(), ct);
        if (!result.Succeeded) return NotFound(new { message = result.Error });
        Response.Headers.CacheControl = "private, max-age=60";
        return File(result.Value!.Data, result.Value.ContentType);
    }

    [HttpPost("trips")]
    public async Task<IActionResult> Start(StartTripRequest request, [FromServices] IValidator<StartTripRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return FromResult(await _trips.StartAsync(this.GetUserId(), request, ct));
    }

    [HttpGet("trips/{tripId:int}")]
    public async Task<IActionResult> Get(int tripId, CancellationToken ct) => FromResult(await _trips.GetAsync(this.GetUserId(), tripId, ct));

    [HttpPost("trips/{tripId:int}/pause")]
    public async Task<IActionResult> Pause(int tripId, CancellationToken ct) => FromResult(await _trips.PauseAsync(this.GetUserId(), tripId, ct));

    [HttpPost("trips/{tripId:int}/resume")]
    public async Task<IActionResult> Resume(int tripId, CancellationToken ct) => FromResult(await _trips.ResumeAsync(this.GetUserId(), tripId, ct));

    [HttpPost("trips/{tripId:int}/end")]
    public async Task<IActionResult> End(int tripId, CancellationToken ct) => FromResult(await _trips.EndAsync(this.GetUserId(), tripId, ct));

    [HttpGet("trips/{tripId:int}/handovers")]
    public async Task<IActionResult> Handovers(int tripId, CancellationToken ct) => FromResult(await _handovers.ListAsync(this.GetUserId(), tripId, ct));

    /// <summary>Step 1: the student's RFID card. The server derives the checkpoint from the trip direction and the stop.</summary>
    [HttpPost("trips/{tripId:int}/scans")]
    [EnableRateLimiting(RateLimitPolicies.RfidScan)]
    public async Task<IActionResult> Scan(int tripId, TripScanRequest request, [FromServices] IValidator<TripScanRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return FromResult(await _handovers.ScanAsync(this.GetUserId(), tripId, request, ct));
    }

    [HttpGet("handovers/{handoverId:int}")]
    public async Task<IActionResult> Handover(int handoverId, CancellationToken ct) => FromResult(await _handovers.GetAsync(this.GetUserId(), handoverId, ct));

    /// <summary>Step 2a: a fresh single-use head-turn challenge for the guardian at the bus door.</summary>
    [HttpPost("handovers/{handoverId:int}/challenge")]
    [EnableRateLimiting(RateLimitPolicies.LiveVerify)]
    public async Task<IActionResult> Challenge(int handoverId, CancellationToken ct) =>
        FromResult(await _handovers.IssueChallengeAsync(this.GetUserId(), handoverId, ct));

    /// <summary>Step 2b + 3: the live burst. Only when every face layer passes is the checkpoint recorded, automatically.</summary>
    [HttpPost("handovers/{handoverId:int}/live-verify")]
    [EnableRateLimiting(RateLimitPolicies.LiveVerify)]
    [RequestSizeLimit(FaceUploads.LiveBurstRequestLimit)]
    public async Task<IActionResult> LiveVerify(int handoverId, LiveVerifyRequest request, [FromServices] IValidator<LiveVerifyRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return FromResult(await _handovers.LiveVerifyAsync(this.GetUserId(), handoverId, request, ct));
    }

    private IActionResult FromResult<T>(Result<T> result)
    {
        if (result.Succeeded) return Ok(result.Value);
        return result.Error is TripService.TripNotFound or TripHandoverService.HandoverNotFound
            ? NotFound(new { message = result.Error })
            : BadRequest(new { message = result.Error });
    }
}

/// <summary>Admin management of driver app access, trips, discrepancies and stop-assignment problems.</summary>
[ApiController]
[Route("api/transport-ops")]
[Authorize(Policy = "AdminOnly")]
public class TransportOpsController : ControllerBase
{
    private readonly IDriverAuthService _auth;
    private readonly ITripAdminService _admin;
    private readonly ITripHandoverService _handovers;
    private readonly SchoolClock _clock;

    public TransportOpsController(IDriverAuthService auth, ITripAdminService admin, ITripHandoverService handovers, SchoolClock clock)
    {
        _auth = auth;
        _admin = admin;
        _handovers = handovers;
        _clock = clock;
    }

    public record SetDriverLoginRequest(bool Enabled);

    [HttpPost("drivers/{driverId:int}/login")]
    public async Task<IActionResult> SetLogin(int driverId, SetDriverLoginRequest request, CancellationToken ct)
    {
        var result = await _auth.SetLoginEnabledAsync(driverId, request.Enabled, ct);
        return result.Succeeded ? NoContent() : NotFound(new { message = result.Error });
    }

    /// <summary>Issues a single-use activation code (24 h) and enables driver app sign-in. The code is shown only in this response.</summary>
    [HttpPost("drivers/{driverId:int}/activation-code")]
    public async Task<IActionResult> IssueCode(int driverId, CancellationToken ct)
    {
        var result = await _auth.IssueActivationCodeAsync(driverId, this.GetUserId(), ct);
        return result.Succeeded ? Ok(result.Value) : BadRequest(new { message = result.Error });
    }

    [HttpGet("drivers/{driverId:int}/access")]
    public async Task<IActionResult> Access(int driverId, CancellationToken ct)
    {
        var result = await _auth.GetAccessAsync(driverId, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { message = result.Error });
    }

    [HttpGet("drivers/{driverId:int}/devices")]
    public async Task<IActionResult> Devices(int driverId, CancellationToken ct)
    {
        var result = await _auth.ListDevicesAsync(driverId, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { message = result.Error });
    }

    [HttpPost("drivers/{driverId:int}/devices/{deviceId:int}/revoke")]
    public async Task<IActionResult> Revoke(int driverId, int deviceId, CancellationToken ct)
    {
        var result = await _auth.RevokeDeviceAsync(driverId, deviceId, ct);
        return result.Succeeded ? NoContent() : NotFound(new { message = result.Error });
    }

    /// <summary>Trips on a school date (default today at the school).</summary>
    [HttpGet("trips")]
    public async Task<IActionResult> Trips([FromQuery] DateOnly? date, CancellationToken ct) =>
        Ok(await _admin.ListTripsAsync(date ?? _clock.Today, ct));

    [HttpGet("trips/{tripId:int}")]
    public async Task<IActionResult> Trip(int tripId, CancellationToken ct)
    {
        var result = await _admin.GetTripAsync(tripId, ct);
        if (!result.Succeeded) return NotFound(new { message = result.Error });
        return Ok(new { trip = result.Value, handovers = await _handovers.ListForTripAsync(tripId, ct) });
    }

    [HttpGet("trips/{tripId:int}/location")]
    public async Task<IActionResult> TripLocation(int tripId, [FromServices] ILocationService locations, CancellationToken ct)
    {
        var result = await locations.GetAsync(tripId, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { message = result.Error });
    }

    /// <summary>The live fleet: buses, open trips, trusted GPS positions, on-board counts and open emergencies.</summary>
    [HttpGet("fleet")]
    public async Task<IActionResult> Fleet([FromServices] IFleetDashboardService fleet, CancellationToken ct) => Ok(await fleet.GetAsync(ct));

    [HttpGet("emergencies")]
    public async Task<IActionResult> Emergencies([FromQuery] bool unresolvedOnly, [FromServices] IEmergencyService emergencies, CancellationToken ct) =>
        Ok(await emergencies.ListAsync(unresolvedOnly, ct));

    [HttpGet("emergencies/{emergencyId:int}")]
    public async Task<IActionResult> EmergencyDetail(int emergencyId, [FromServices] IEmergencyService emergencies, CancellationToken ct)
    {
        var result = await emergencies.GetAsync(emergencyId, ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { message = result.Error });
    }

    [HttpPost("emergencies/{emergencyId:int}/acknowledge")]
    public async Task<IActionResult> AcknowledgeEmergency(int emergencyId, [FromServices] IEmergencyService emergencies, CancellationToken ct)
    {
        var result = await emergencies.AcknowledgeAsync(emergencyId, this.GetUserId(), ct);
        return result.Succeeded ? Ok(result.Value) : BadRequest(new { message = result.Error });
    }

    [HttpPost("emergencies/{emergencyId:int}/resolve")]
    public async Task<IActionResult> ResolveEmergency(int emergencyId, ResolveEmergencyRequest request, [FromServices] IEmergencyService emergencies, CancellationToken ct)
    {
        var result = await emergencies.ResolveAsync(emergencyId, this.GetUserId(), request, ct);
        return result.Succeeded ? Ok(result.Value) : BadRequest(new { message = result.Error });
    }

    [HttpGet("discrepancies")]
    public async Task<IActionResult> Discrepancies(CancellationToken ct) => Ok(await _admin.ListUnresolvedDiscrepanciesAsync(ct));

    [HttpPost("discrepancies/{discrepancyId:int}/resolve")]
    public async Task<IActionResult> Resolve(int discrepancyId, ResolveDiscrepancyRequest request, [FromServices] IValidator<ResolveDiscrepancyRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        var result = await _admin.ResolveDiscrepancyAsync(discrepancyId, this.GetUserId(), request, ct);
        return result.Succeeded ? NoContent() : BadRequest(new { message = result.Error });
    }

    /// <summary>Students whose pickup or drop-off stop would block a home handover, with the reason, so they can be fixed before trips run.</summary>
    [HttpGet("stop-issues")]
    public async Task<IActionResult> StopIssues(CancellationToken ct) => Ok(await _admin.GetStopIssuesAsync(ct));
}
