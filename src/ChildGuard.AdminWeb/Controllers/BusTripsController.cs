using ChildGuard.AdminWeb.Services;
using ChildGuard.Application.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace ChildGuard.AdminWeb.Controllers;

/// <summary>
/// Bus trips as the school office sees them: today's trips and every scan attempt, safety discrepancies to resolve,
/// students whose stops would block a home handover, and driver app access. Nothing here approves a routine boarding
/// or exit: those are decided automatically by the API from the RFID card and the guardian's live face.
/// </summary>
public class BusTripsController : BaseAdminController
{
    public BusTripsController(ApiClient api) : base(api) { }

    public sealed record TripDetailDto(AdminTripDto Trip, List<TripHandoverDto> Handovers);

    public async Task<IActionResult> Index(DateOnly? date, CancellationToken ct)
    {
        SetPage("Bus Trips", "Transport");
        var day = date ?? SchoolTimeToday();
        var trips = await Api.GetAsync<List<AdminTripDto>>($"/api/transport-ops/trips?date={day:yyyy-MM-dd}", ct);
        if (!trips.Succeeded) ViewBag.LoadError = trips.Error;
        var discrepancies = await Api.GetAsync<List<TripDiscrepancyDto>>("/api/transport-ops/discrepancies", ct);
        var issues = await Api.GetAsync<List<StopIssueDto>>("/api/transport-ops/stop-issues", ct);
        var gps = new Dictionary<int, TripLocationDto>();
        foreach (var t in trips.Value ?? new())
        {
            var g = await Api.GetAsync<TripLocationDto>($"/api/transport-ops/trips/{t.Trip.TripId}/location", ct);
            if (g.Succeeded) gps[t.Trip.TripId] = g.Value!;
        }
        ViewBag.Gps = gps;
        ViewBag.Date = day;
        ViewBag.Discrepancies = discrepancies.Value ?? new();
        ViewBag.StopIssueCount = issues.Value?.Count ?? 0;
        return View(trips.Value ?? new());
    }

    public async Task<IActionResult> Trip(int id, CancellationToken ct)
    {
        var r = await Api.GetAsync<TripDetailDto>($"/api/transport-ops/trips/{id}", ct);
        if (!r.Succeeded) return NotFound();
        SetPage($"Trip · Bus {r.Value!.Trip.Trip.BusNumber}", "Transport");
        ViewBag.Gps = (await Api.GetAsync<TripLocationDto>($"/api/transport-ops/trips/{id}/location", ct)).Value;
        return View(r.Value);
    }

    public async Task<IActionResult> StopIssues(CancellationToken ct)
    {
        SetPage("Stop assignment issues", "Transport");
        var r = await Api.GetAsync<List<StopIssueDto>>("/api/transport-ops/stop-issues", ct);
        if (!r.Succeeded) ViewBag.LoadError = r.Error;
        return View(r.Value ?? new());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Resolve(int id, string resolution, int? tripId, CancellationToken ct)
    {
        var r = await Api.PostAsync($"/api/transport-ops/discrepancies/{id}/resolve", new ResolveDiscrepancyRequest(resolution ?? ""), ct);
        TempData[r.Succeeded ? "Success" : "Error"] = r.Succeeded ? "Discrepancy resolved and recorded in the audit log." : r.Error;
        return tripId is int t ? RedirectToAction(nameof(Trip), new { id = t }) : RedirectToAction(nameof(Index));
    }

    // ---- live fleet

    public async Task<IActionResult> Fleet(CancellationToken ct)
    {
        SetPage("Live fleet", "Transport");
        var r = await Api.GetAsync<FleetDashboardDto>("/api/transport-ops/fleet", ct);
        if (!r.Succeeded) ViewBag.LoadError = r.Error;
        ViewBag.TileUrl = HttpContext.RequestServices.GetRequiredService<IConfiguration>()["Map:TileUrl"]
                          ?? "https://tile.openstreetmap.org/{z}/{x}/{y}.png";
        return View(r.Value);
    }

    /// <summary>Feeds fleet.js every 15 s. Never cached.</summary>
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> FleetData(CancellationToken ct)
    {
        var r = await Api.GetAsync<FleetDashboardDto>("/api/transport-ops/fleet", ct);
        return r.Succeeded && r.Value is not null ? Json(r.Value) : StatusCode(r.StatusCode == 0 ? 503 : r.StatusCode, new { message = r.Error });
    }

    // ---- emergencies

    public async Task<IActionResult> Emergencies(CancellationToken ct)
    {
        SetPage("Bus emergencies", "Transport");
        var r = await Api.GetAsync<List<EmergencyDto>>("/api/transport-ops/emergencies", ct);
        if (!r.Succeeded) ViewBag.LoadError = r.Error;
        return View(r.Value ?? new());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AcknowledgeEmergency(int id, CancellationToken ct)
    {
        var r = await Api.PostAsync($"/api/transport-ops/emergencies/{id}/acknowledge", new { }, ct);
        TempData[r.Succeeded ? "Success" : "Error"] = r.Succeeded ? "Emergency acknowledged. The driver's app shows that the school is handling it." : r.Error;
        return Redirect($"/BusTrips/Emergencies#emergency-{id}");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResolveEmergency(int id, string resolution, CancellationToken ct)
    {
        var r = await Api.PostAsync($"/api/transport-ops/emergencies/{id}/resolve", new ResolveEmergencyRequest(resolution ?? ""), ct);
        TempData[r.Succeeded ? "Success" : "Error"] = r.Succeeded ? "Emergency resolved and recorded in the audit log." : r.Error;
        return Redirect($"/BusTrips/Emergencies#emergency-{id}");
    }

    /// <summary>Feeds the red banner on every page (emergency-banner.js). Only unresolved emergencies; never cached.</summary>
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> EmergencyBanner(CancellationToken ct)
    {
        var r = await Api.GetAsync<List<EmergencyDto>>("/api/transport-ops/emergencies?unresolvedOnly=true", ct);
        if (!r.Succeeded || r.Value is null) return StatusCode(r.StatusCode == 0 ? 503 : r.StatusCode, new { message = r.Error });
        var open = r.Value.Where(e => e.Status == ChildGuard.Domain.Enums.EmergencyStatus.Open).ToList();
        return Json(new
        {
            open = open.Count,
            acknowledged = r.Value.Count - open.Count,
            latest = open.Select(e => new
            {
                id = e.EmergencyId,
                title = $"{EmergencyLabel(e.Type)} on bus {e.BusNumber}",
                at = e.ReceivedAt.ToSchoolTime().ToString("HH:mm"),
                driver = e.DriverName
            }).Take(3)
        });
    }

    public static string EmergencyLabel(ChildGuard.Domain.Enums.EmergencyType t) => t switch
    {
        ChildGuard.Domain.Enums.EmergencyType.Medical => "Medical emergency",
        ChildGuard.Domain.Enums.EmergencyType.Accident => "Accident",
        ChildGuard.Domain.Enums.EmergencyType.VehicleBreakdown => "Vehicle breakdown",
        ChildGuard.Domain.Enums.EmergencyType.StudentSafety => "Student safety issue",
        ChildGuard.Domain.Enums.EmergencyType.Security => "Security incident",
        _ => "Other emergency"
    };

    // ---- driver app access (shown on the driver's page)

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> IssueCode(int driverId, CancellationToken ct)
    {
        var r = await Api.PostAsync<DriverActivationCodeDto>($"/api/transport-ops/drivers/{driverId}/activation-code", new { }, ct);
        if (r.Succeeded)
        {
            // Shown once on the next page view; the API keeps only a hash.
            TempData["ActivationCode"] = r.Value!.Code;
            TempData["ActivationExpires"] = r.Value.ExpiresAt.ToString("O");
        }
        else TempData["Error"] = r.Error;
        return Redirect($"/Transportation/Driver/{driverId}#driver-app");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetLogin(int driverId, bool enabled, CancellationToken ct)
    {
        var r = await Api.PostAsync($"/api/transport-ops/drivers/{driverId}/login", new { enabled }, ct);
        TempData[r.Succeeded ? "Success" : "Error"] = r.Succeeded ? (enabled ? "Driver app sign-in enabled." : "Driver app sign-in disabled. Open sessions end now.") : r.Error;
        return Redirect($"/Transportation/Driver/{driverId}#driver-app");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeDevice(int driverId, int deviceId, CancellationToken ct)
    {
        var r = await Api.PostAsync($"/api/transport-ops/drivers/{driverId}/devices/{deviceId}/revoke", new { }, ct);
        TempData[r.Succeeded ? "Success" : "Error"] = r.Succeeded ? "Phone revoked. It is signed out now." : r.Error;
        return Redirect($"/Transportation/Driver/{driverId}#driver-app");
    }

    private static DateOnly SchoolTimeToday() => SchoolTime.TodayDate;
}
