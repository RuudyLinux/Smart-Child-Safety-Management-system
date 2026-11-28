using System.Globalization;
using System.Net;
using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Services;

/// <summary>
/// Bus emergencies reported by drivers (see <see cref="IEmergencyService"/>). The report is stored first, so it exists
/// even if an email fails; every send is counted (sent / failed) on the report for the office to see. Guardians are told
/// only about a bus their child is recorded on, in calm words, and never the description the driver typed.
/// </summary>
public class EmergencyService : IEmergencyService
{
    public const string NoBusMessage =
        "You are not assigned to a bus, so the report cannot be linked to one. If anyone is in danger, call 112 now, then call the school.";

    private readonly IEmergencyRepository _repo;
    private readonly ITripRepository _trips;
    private readonly ILocationRepository _locations;
    private readonly IStudentRepository _students;
    private readonly INotificationRepository _notifications;
    private readonly IPushNotificationSender _push;
    private readonly IEmailSender _email;
    private readonly SchoolClock _clock;
    private readonly IAuditTrail _audit;

    public EmergencyService(IEmergencyRepository repo, ITripRepository trips, ILocationRepository locations, IStudentRepository students,
        INotificationRepository notifications, IPushNotificationSender push, IEmailSender email, SchoolClock clock, IAuditTrail? audit = null)
    {
        _repo = repo;
        _trips = trips;
        _locations = locations;
        _students = students;
        _notifications = notifications;
        _push = push;
        _email = email;
        _clock = clock;
        _audit = audit ?? NullAuditTrail.Instance;
    }

    public static string Label(EmergencyType t) => t switch
    {
        EmergencyType.Medical => "Medical emergency",
        EmergencyType.Accident => "Accident",
        EmergencyType.VehicleBreakdown => "Vehicle breakdown",
        EmergencyType.StudentSafety => "Student safety issue",
        EmergencyType.Security => "Security incident",
        _ => "Other emergency"
    };

    // ------------------------------------------------------------------ driver

    public async Task<Result<EmergencyDto>> ReportAsync(int driverId, ReportEmergencyRequest r, CancellationToken ct = default)
    {
        var clientId = r.ClientReportId?.Trim() ?? "";
        if (clientId.Length is 0 or > 64) return Result<EmergencyDto>.Failure("The report needs an id of up to 64 characters.");
        if (!Enum.IsDefined(r.Type)) return Result<EmergencyDto>.Failure("Choose the kind of emergency.");
        var text = string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim();
        if (text?.Length > 1000) return Result<EmergencyDto>.Failure("Keep the description under 1000 characters.");
        if (r.Type == EmergencyType.Other && (text is null || text.Length < 3)) return Result<EmergencyDto>.Failure("Say briefly what happened.");
        if ((r.Latitude is null) != (r.Longitude is null)) return Result<EmergencyDto>.Failure("Send both latitude and longitude, or neither.");
        if (r.Latitude is < -90 or > 90 || r.Longitude is < -180 or > 180) return Result<EmergencyDto>.Failure("The position is out of range.");

        var existing = await _repo.GetByClientIdAsync(driverId, clientId, ct);
        if (existing is not null) return Result<EmergencyDto>.Success(ToDto(existing));

        var trip = await _trips.GetOpenTripForDriverAsync(driverId, ct);
        var buses = await _trips.GetDriverBusesAsync(driverId, ct);
        var bus = trip is not null ? buses.FirstOrDefault(b => b.BusId == trip.BusId) ?? trip.Bus
            : r.BusId is int id ? buses.FirstOrDefault(b => b.BusId == id)
            : buses.FirstOrDefault();
        if (bus is null) return Result<EmergencyDto>.Failure(NoBusMessage);

        var now = _clock.UtcNow;
        var e = new BusEmergency
        {
            DriverId = driverId, Driver = bus.Driver!, BusId = bus.BusId, Bus = bus, BusTripId = trip?.BusTripId, Trip = trip,
            Type = r.Type, Description = text, ClientReportId = clientId, ReportedAt = r.ReportedAt?.ToUniversalTime(), ReceivedAt = now
        };
        if (r.Latitude is double lat && r.Longitude is double lon)
        {
            (e.Latitude, e.Longitude, e.AccuracyMeters, e.LocationRecordedAt, e.LocationSource) =
                (lat, lon, r.Accuracy, r.LocationRecordedAt?.ToUniversalTime() ?? now, "Phone");
        }
        else if (trip is not null && await _locations.GetLastGoodAsync(trip.BusTripId, ct) is { } fix)
        {
            (e.Latitude, e.Longitude, e.AccuracyMeters, e.LocationRecordedAt, e.LocationSource) =
                (fix.Latitude, fix.Longitude, fix.AccuracyMeters, fix.RecordedAt, "LastTripFix");
        }

        await _repo.AddAsync(e, ct);
        try
        {
            await _audit.SaveWithAuditAsync(_repo.SaveChangesAsync, () => new AuditEvent("BusEmergencyReported", "BusEmergency", e.BusEmergencyId,
                $"{Label(e.Type)} reported on bus {bus.BusNumber}") { Details = new { type = e.Type.ToString(), trip = e.BusTripId } }, ct);
        }
        catch (ConcurrencyConflictException)
        {
            // The same report arrived twice at once: the stored one stands.
            var stored = await _repo.GetByClientIdAsync(driverId, clientId, ct);
            return stored is null ? Result<EmergencyDto>.Failure("The report could not be saved. Send it again.") : Result<EmergencyDto>.Success(ToDto(stored));
        }

        await EmailAdminsAsync(e, ct);
        await NotifyGuardiansAsync(e, ct);
        e.Version++;
        await _repo.SaveChangesAsync(ct);
        return Result<EmergencyDto>.Success(ToDto(e));
    }

    public async Task<Result<EmergencyDto>> GetForDriverAsync(int driverId, int emergencyId, CancellationToken ct = default)
    {
        var e = await _repo.GetAsync(emergencyId, ct);
        return e is null || e.DriverId != driverId ? Result<EmergencyDto>.Failure("Emergency report not found.") : Result<EmergencyDto>.Success(ToDto(e));
    }

    // ------------------------------------------------------------------ admin

    public async Task<List<EmergencyDto>> ListAsync(bool unresolvedOnly, CancellationToken ct = default) =>
        (await _repo.ListAsync(unresolvedOnly, unresolvedOnly ? 200 : 100, ct)).Select(ToDto).ToList();

    public async Task<Result<EmergencyDto>> GetAsync(int emergencyId, CancellationToken ct = default)
    {
        var e = await _repo.GetAsync(emergencyId, ct);
        return e is null ? Result<EmergencyDto>.Failure("Emergency report not found.") : Result<EmergencyDto>.Success(ToDto(e));
    }

    public async Task<Result<EmergencyDto>> AcknowledgeAsync(int emergencyId, int adminId, CancellationToken ct = default)
    {
        var e = await _repo.GetAsync(emergencyId, ct);
        if (e is null) return Result<EmergencyDto>.Failure("Emergency report not found.");
        if (e.Status == EmergencyStatus.Resolved) return Result<EmergencyDto>.Failure("This emergency is already resolved.");
        if (e.Status == EmergencyStatus.Open)
        {
            e.Status = EmergencyStatus.Acknowledged;
            e.AcknowledgedAt = _clock.UtcNow;
            e.AcknowledgedByAdminId = adminId;
            e.Version++;
            _audit.Record(new AuditEvent("BusEmergencyAcknowledged", "BusEmergency", e.BusEmergencyId, $"{Label(e.Type)} acknowledged") { ActorAdminId = adminId });
            if (!await TrySaveAsync(ct)) return await GetAsync(emergencyId, ct);
        }
        return Result<EmergencyDto>.Success(ToDto(e));
    }

    public async Task<Result<EmergencyDto>> ResolveAsync(int emergencyId, int adminId, ResolveEmergencyRequest request, CancellationToken ct = default)
    {
        var text = request.Resolution?.Trim() ?? "";
        if (text.Length < 5) return Result<EmergencyDto>.Failure("Describe how the emergency was handled.");
        if (text.Length > 1000) return Result<EmergencyDto>.Failure("Keep the resolution under 1000 characters.");
        var e = await _repo.GetAsync(emergencyId, ct);
        if (e is null) return Result<EmergencyDto>.Failure("Emergency report not found.");
        if (e.Status == EmergencyStatus.Resolved) return Result<EmergencyDto>.Failure("This emergency is already resolved.");
        var now = _clock.UtcNow;
        if (e.AcknowledgedAt is null) (e.AcknowledgedAt, e.AcknowledgedByAdminId) = (now, adminId);
        e.Status = EmergencyStatus.Resolved;
        e.ResolvedAt = now;
        e.ResolvedByAdminId = adminId;
        e.Resolution = text;
        e.Version++;
        _audit.Record(new AuditEvent("BusEmergencyResolved", "BusEmergency", e.BusEmergencyId, $"{Label(e.Type)} resolved") { ActorAdminId = adminId, Reason = text });
        if (!await TrySaveAsync(ct)) return Result<EmergencyDto>.Failure("Someone else changed this emergency at the same moment. Reload and try again.");
        return Result<EmergencyDto>.Success(ToDto(e));
    }

    // ------------------------------------------------------------------ helpers

    private async Task<bool> TrySaveAsync(CancellationToken ct)
    {
        try { await _repo.SaveChangesAsync(ct); return true; }
        catch (ConcurrencyConflictException) { return false; }
    }

    private async Task EmailAdminsAsync(BusEmergency e, CancellationToken ct)
    {
        var inv = CultureInfo.InvariantCulture;
        var when = _clock.ToLocal(e.ReceivedAt);
        var where = e.Latitude is double lat && e.Longitude is double lon
            ? $"{lat.ToString("0.000000", inv)}, {lon.ToString("0.000000", inv)} (https://www.openstreetmap.org/?mlat={lat.ToString("0.000000", inv)}&mlon={lon.ToString("0.000000", inv)}#map=17/{lat.ToString("0.000000", inv)}/{lon.ToString("0.000000", inv)})"
              + (e.LocationSource == "LastTripFix" ? " - last GPS position of the trip" : "")
            : "not available";
        var subject = $"EMERGENCY: {Label(e.Type)} on bus {e.Bus.BusNumber}";
        var lines = new[]
        {
            $"{Label(e.Type)} reported by the driver at {when:HH:mm} ({when:d MMM yyyy}).",
            $"Bus: {e.Bus.BusNumber}{(e.Bus.RegistrationNumber is null ? "" : $" ({e.Bus.RegistrationNumber})")}",
            $"Driver: {e.Driver?.FullName ?? "unknown"}{(e.Driver?.Phone is null ? "" : $", phone {e.Driver.Phone}")}",
            $"Trip: {(e.Trip is null ? "no trip open" : e.Trip.Direction == TripDirection.ToSchool ? "morning trip to school" : "afternoon trip home")}",
            $"Position: {where}",
            $"Driver's description: {e.Description ?? "(none)"}",
            "",
            "Acknowledge it on the admin portal (Bus Trips - Emergencies) so the driver and the other administrators know it is being handled."
        };
        var textBody = string.Join("\n", lines);
        var html = "<p>" + string.Join("<br>", lines.Select(WebUtility.HtmlEncode)) + "</p>";
        foreach (var (name, email) in await _repo.GetActiveAdminContactsAsync(ct))
        {
            var result = await _email.SendAsync(new EmailMessage(email, name, subject, html, textBody), ct);
            if (result.Succeeded) e.AdminEmailsSent++;
            else e.AdminEmailsFailed++;
        }
    }

    private async Task NotifyGuardiansAsync(BusEmergency e, CancellationToken ct)
    {
        if (e.Trip is not { } trip) return;
        var onBoard = (await _trips.GetLatestEventsAsync(await _trips.GetTripStudentIdsAsync(trip.BusTripId, ct), _clock.StartOfDayUtc(trip.ServiceDate), ct))
            .Where(x => x.BusTripId == trip.BusTripId && TripService.LeavesStudentOnBus(trip.Direction, x.EventType))
            .Select(x => x.StudentId).ToList();
        var sent = new Dictionary<int, int>();
        foreach (var sid in onBoard)
            foreach (var link in await _students.GetLinkedGuardiansAsync(sid, ct))
                sent.TryAdd(link.GuardianId, sid);
        if (sent.Count == 0) return;
        var title = $"Bus {e.Bus.BusNumber}: {Label(e.Type).ToLowerInvariant()} reported";
        var message = $"The driver of bus {e.Bus.BusNumber} reported a {Label(e.Type).ToLowerInvariant()}. The school has been alerted and will contact you with details.";
        foreach (var (guardianId, studentId) in sent)
            await _notifications.AddAsync(new Notification
            {
                GuardianId = guardianId, StudentId = studentId, Type = NotificationType.Transport, Title = title, Message = message,
                RelatedEntityType = nameof(BusEmergency), RelatedEntityId = e.BusEmergencyId, SentAt = _clock.UtcNow
            }, ct);
        await _notifications.SaveChangesAsync(ct);
        foreach (var guardianId in sent.Keys) await _push.SendAsync(title, message, guardianId, ct);
        e.GuardiansNotified = sent.Count;
    }

    private static EmergencyDto ToDto(BusEmergency e) => new(
        e.BusEmergencyId, e.Type, e.Status, e.Description, e.BusId, e.Bus?.BusNumber ?? "", e.Bus?.RegistrationNumber,
        e.DriverId, e.Driver?.FullName ?? "", e.Driver?.Phone, e.BusTripId, e.Trip?.Direction,
        e.Latitude, e.Longitude, e.AccuracyMeters, e.LocationRecordedAt, e.LocationSource, e.ReportedAt, e.ReceivedAt,
        e.AcknowledgedAt, e.AcknowledgedByAdminId, e.ResolvedAt, e.ResolvedByAdminId, e.Resolution,
        e.AdminEmailsSent, e.AdminEmailsFailed, e.GuardiansNotified);
}
