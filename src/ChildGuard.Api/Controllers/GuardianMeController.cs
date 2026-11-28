using ChildGuard.Api.Security;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Interfaces;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ChildGuard.Api.Controllers;

/// <summary>Self-service endpoints for the authenticated Guardian — backs the Flutter app.</summary>
[ApiController]
[Route("api/me")]
[Authorize(Policy = "GuardianOnly")]
public class GuardianMeController : ControllerBase
{
    /// <summary>Why a guardian cannot change their profile photo or face photos: the office does that, so nobody can swap the face that releases a child.</summary>
    public const string OfficeManagesPhotos =
        "Photos and face photos are managed by the school office. Please ask the school office to update them.";

    private readonly IGuardianService _guardianService;
    private readonly IPhotoService _photos;
    private readonly IAuthService _authService;
    private readonly IAttendanceJourneyService _attendanceJourney;
    private readonly INotificationService _notificationService;
    private readonly IValidator<UpdateProfileRequest> _profileValidator;
    private readonly IValidator<RegisterDeviceTokenRequest> _deviceTokenValidator;
    private readonly IGuardianFaceReferenceService _faceReferences;
    private readonly IGuardianPortalReadService _portal;

    public GuardianMeController(
        IGuardianService guardianService,
        IPhotoService photos,
        IAuthService authService,
        IAttendanceJourneyService attendanceJourney,
        INotificationService notificationService,
        IValidator<UpdateProfileRequest> profileValidator,
        IValidator<RegisterDeviceTokenRequest> deviceTokenValidator,
        IGuardianFaceReferenceService faceReferences,
        IGuardianPortalReadService portal)
    {
        _portal = portal;
        _faceReferences = faceReferences;
        _guardianService = guardianService;
        _photos = photos;
        _authService = authService;
        _attendanceJourney = attendanceJourney;
        _notificationService = notificationService;
        _profileValidator = profileValidator;
        _deviceTokenValidator = deviceTokenValidator;
    }

    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile(CancellationToken ct)
    {
        var result = await _guardianService.GetByIdAsync(this.GetUserId(), ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { message = result.Error });
    }

    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile(UpdateProfileRequest request, CancellationToken ct)
    {
        await _profileValidator.ValidateAndThrowAsync(request, ct);
        var result = await _guardianService.UpdateProfileAsync(this.GetUserId(), request, ct);
        return result.Succeeded ? Ok(new { message = "Profile updated." }) : BadRequest(new { message = result.Error });
    }

    [HttpGet("students/{studentId:int}/attendance")]
    public async Task<IActionResult> GetStudentAttendance(
        int studentId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        if (!await OwnsStudentAsync(studentId, ct)) return Forbid();
        return Ok(await _attendanceJourney.GetAttendanceAsync(studentId, from, to, ct));
    }

    [HttpGet("students/{studentId:int}/journey")]
    public async Task<IActionResult> GetStudentJourney(
        int studentId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        if (!await OwnsStudentAsync(studentId, ct)) return Forbid();
        // No range: the original full history, unchanged. With a range: school-calendar dates, inclusive.
        if (from is null && to is null)
            return Ok(await _attendanceJourney.GetJourneyHistoryAsync(studentId, ct));
        var end = to ?? from!.Value;
        var start = from ?? end;
        if (start > end) return BadRequest(new { message = "The start date must be on or before the end date." });
        return Ok(await _portal.GetJourneyAsync(this.GetUserId(), studentId, start, end, ct));
    }

    // ---- Guardian app read models: dashboard, student details, transport, reports, pickups ----

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard(CancellationToken ct)
    {
        var dashboard = await _portal.GetDashboardAsync(this.GetUserId(), ct);
        return dashboard is null ? NotFound(new { message = "Guardian not found." }) : Ok(dashboard);
    }

    [HttpGet("students")]
    public async Task<IActionResult> GetMyStudents(CancellationToken ct) =>
        Ok(await _portal.GetChildrenAsync(this.GetUserId(), ct));

    [HttpGet("students/{studentId:int}")]
    public async Task<IActionResult> GetStudentDetail(int studentId, CancellationToken ct)
    {
        var detail = await _portal.GetStudentDetailAsync(this.GetUserId(), studentId, ct);
        return detail is null ? Forbid() : Ok(detail);
    }

    /// <summary>
    /// The child's bus right now: bus, driver, route and stops, the trip, and (only while the trip is open) the bus
    /// position, GPS status and an arrival estimate for the child's own stop.
    /// </summary>
    [HttpGet("students/{studentId:int}/bus-live")]
    public async Task<IActionResult> BusLive(int studentId, [FromServices] IParentTrackingService tracking, CancellationToken ct)
    {
        var live = await tracking.GetLiveAsync(this.GetUserId(), studentId, ct);
        return live is null ? Forbid() : Ok(live);
    }

    [HttpGet("students/{studentId:int}/report")]
    public async Task<IActionResult> GetStudentReport(
        int studentId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        if (!await _portal.IsLinkedAsync(this.GetUserId(), studentId, ct)) return Forbid();
        var result = await _portal.GetReportAsync(this.GetUserId(), studentId, from, to, ct);
        return result.Succeeded ? Ok(result.Value) : BadRequest(new { message = result.Error });
    }

    [HttpGet("pickups")]
    public async Task<IActionResult> GetPickups(
        [FromQuery] int? studentId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        if (studentId is not null && !await _portal.IsLinkedAsync(this.GetUserId(), studentId.Value, ct)) return Forbid();
        return Ok(await _portal.GetPickupsAsync(this.GetUserId(), studentId, from, to, ct));
    }

    [HttpGet("notifications")]
    public async Task<IActionResult> GetNotifications(CancellationToken ct) =>
        Ok(await _notificationService.GetForGuardianAsync(this.GetUserId(), ct));

    [HttpPatch("notifications/{id:int}/read")]
    public async Task<IActionResult> MarkNotificationRead(int id, CancellationToken ct)
    {
        var result = await _notificationService.MarkReadAsync(id, this.GetUserId(), ct);
        return result.Succeeded ? Ok(new { message = "Marked read." }) : NotFound(new { message = result.Error });
    }

    // ---- Trusted devices: phones that skip the emailed OTP ----

    /// <summary>
    /// Trusts this phone. The session that calls this already passed the OTP, so an app that was installed
    /// before trusted devices existed enrols itself here instead of asking for another code.
    /// </summary>
    [HttpPost("trusted-devices")]
    public async Task<IActionResult> EnrollTrustedDevice(EnrollTrustedDeviceRequest request, CancellationToken ct)
    {
        var result = await _authService.EnrollTrustedDeviceAsync(this.GetUserId(), request.Label, ct);
        if (!result.Succeeded) return BadRequest(new { message = result.Error });
        Response.Headers.CacheControl = "no-store";
        return Ok(new { deviceToken = result.Value });
    }

    [HttpGet("trusted-devices")]
    public async Task<IActionResult> ListTrustedDevices(CancellationToken ct) =>
        Ok(await _authService.ListTrustedDevicesAsync(this.GetUserId(), ct));

    /// <summary>Stops trusting every phone: each one needs the OTP at its next sign-in.</summary>
    [HttpDelete("trusted-devices")]
    public async Task<IActionResult> RevokeAllTrustedDevices(CancellationToken ct) =>
        Ok(new { revoked = await _authService.RevokeTrustedDevicesAsync(this.GetUserId(), null, ct) });

    [HttpDelete("trusted-devices/{id:int}")]
    public async Task<IActionResult> RevokeTrustedDevice(int id, CancellationToken ct)
    {
        var count = await _authService.RevokeTrustedDevicesAsync(this.GetUserId(), id, ct);
        return count > 0 ? Ok(new { revoked = count }) : NotFound(new { message = "Trusted device not found." });
    }

    [HttpPost("device-token")]
    public async Task<IActionResult> RegisterDeviceToken([FromBody] RegisterDeviceTokenRequest request, CancellationToken ct)
    {
        await _deviceTokenValidator.ValidateAndThrowAsync(request, ct);
        var result = await _guardianService.RegisterDeviceTokenAsync(this.GetUserId(), request.FcmToken, ct);
        return result.Succeeded ? Ok(new { message = "Device registered." }) : BadRequest(new { message = result.Error });
    }

    // ---- Photo and face changes: school office only ----
    // A guardian cannot change their profile photo or face photos: only the school office can (admin web), so nobody
    // can swap the face that releases a child. The routes stay so older app builds get this clear message.

    private ObjectResult OfficeOnly() => StatusCode(StatusCodes.Status403Forbidden, new { message = OfficeManagesPhotos });

    [HttpPost("face-registration")]
    public IActionResult RegisterFace(RegisterFaceRequest request) => OfficeOnly();

    // ---- Reference faces ----
    // The guardian's own reference faces only: the id always comes from the token, never the request.

    [HttpGet("face-references")]
    public async Task<IActionResult> GetMyFaceReferences(CancellationToken ct)
    {
        var result = await _faceReferences.ListAsync(this.GetUserId(), ct);
        return result.Succeeded ? Ok(result.Value) : NotFound(new { message = result.Error });
    }

    /// <summary>Checks a photo before it is added, so the app can say "too blurry" or "more than one face" up front.</summary>
    [HttpPost("face-references/analyze")]
    [EnableRateLimiting(RateLimitPolicies.FaceAnalyze)]
    [RequestSizeLimit(FaceUploads.SingleImageRequestLimit)]
    public IActionResult AnalyzeFaceImage(AnalyzeImageRequest request) => OfficeOnly();

    [HttpPost("face-references")]
    [EnableRateLimiting(RateLimitPolicies.FaceAnalyze)]
    [RequestSizeLimit(FaceUploads.SingleImageRequestLimit)]
    public IActionResult AddMyFaceReference(AddFaceReferenceRequest request) => OfficeOnly();

    [HttpDelete("face-references/{referenceId:int}")]
    public IActionResult RemoveMyFaceReference(int referenceId) => OfficeOnly();

    // ---- Photos ----
    // A guardian may read only their own photo (changes are refused above), and may read only the
    // photos of children linked to them. Every route below re-checks that, so
    // knowing another id is never enough to see a child's face.

    [HttpGet("photo")]
    public async Task<IActionResult> GetMyPhoto(CancellationToken ct)
    {
        var result = await _photos.GetGuardianPhotoAsync(this.GetUserId(), ct);
        if (!result.Succeeded) return NotFound(new { message = result.Error });

        var photo = result.Value!;
        Response.Headers.CacheControl = "private, max-age=60";
        return File(photo.Data, photo.ContentType);
    }

    [HttpPost("photo")]
    [RequestSizeLimit(PhotoUploads.RequestSizeLimit)]
    public IActionResult UploadMyPhoto(IFormFile? file) => OfficeOnly();

    [HttpDelete("photo")]
    public IActionResult DeleteMyPhoto() => OfficeOnly();

    [HttpGet("students/{studentId:int}/photo")]
    public async Task<IActionResult> GetStudentPhoto(int studentId, CancellationToken ct)
    {
        if (!await OwnsStudentAsync(studentId, ct)) return Forbid();

        var result = await _photos.GetStudentPhotoAsync(studentId, ct);
        if (!result.Succeeded) return NotFound(new { message = result.Error });

        var photo = result.Value!;
        Response.Headers.CacheControl = "private, max-age=60";
        return File(photo.Data, photo.ContentType);
    }

    private async Task<bool> OwnsStudentAsync(int studentId, CancellationToken ct)
    {
        var profile = await _guardianService.GetByIdAsync(this.GetUserId(), ct);
        return profile.Succeeded && profile.Value!.Students.Any(s => s.StudentId == studentId);
    }
}
