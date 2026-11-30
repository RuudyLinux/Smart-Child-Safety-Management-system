using ChildGuard.Application.Common;
using ChildGuard.Application.DTOs;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Services;

/// <summary>
/// Admin side of bus trips. Admins see trips and every attempt, fix stop assignments before trips run, and resolve
/// safety discrepancies with a written reason. Nothing here approves a routine boarding or exit, and resolving a
/// discrepancy never invents a checkpoint: it records what the school confirmed and who confirmed it.
/// </summary>
public class TripAdminService : ITripAdminService
{
    private readonly ITripRepository _trips;
    private readonly SchoolClock _clock;
    private readonly IAuditTrail _audit;

    public TripAdminService(ITripRepository trips, SchoolClock clock, IAuditTrail? audit = null)
    {
        _trips = trips;
        _clock = clock;
        _audit = audit ?? NullAuditTrail.Instance;
    }

    public async Task<List<AdminTripDto>> ListTripsAsync(DateOnly serviceDate, CancellationToken ct = default)
    {
        var list = new List<AdminTripDto>();
        foreach (var t in (await _trips.ListTripsAsync(serviceDate, ct)).OrderByDescending(t => t.StartedAt))
            list.Add(await ToAdminDtoAsync(t, ct));
        return list;
    }

    public async Task<Result<AdminTripDto>> GetTripAsync(int tripId, CancellationToken ct = default)
    {
        var trip = await _trips.GetTripAsync(tripId, ct);
        return trip is null ? Result<AdminTripDto>.Failure(TripService.TripNotFound) : Result<AdminTripDto>.Success(await ToAdminDtoAsync(trip, ct));
    }

    public async Task<List<StopIssueDto>> GetStopIssuesAsync(CancellationToken ct = default) =>
        (await _trips.GetActiveAssignmentsAsync(ct))
            .Select(a => new
            {
                a,
                pickup = StopAssignmentRules.PickupIssue(a, a.Bus.RouteId),
                drop = StopAssignmentRules.DropIssue(a, a.Bus.RouteId)
            })
            .Where(x => x.pickup is not null || x.drop is not null)
            .OrderBy(x => x.a.Bus.BusNumber).ThenBy(x => x.a.Student.FullName)
            .Select(x => new StopIssueDto(x.a.StudentId, x.a.Student.FullName, x.a.Student.Grade, x.a.BusId, x.a.Bus.BusNumber,
                x.a.Bus.Route?.RouteName, x.a.PickupStop?.Name, x.pickup, x.a.DropStop?.Name, x.drop))
            .ToList();

    public async Task<List<TripDiscrepancyDto>> ListUnresolvedDiscrepanciesAsync(CancellationToken ct = default) =>
        (await _trips.ListUnresolvedDiscrepanciesAsync(ct)).OrderByDescending(d => d.CreatedAt).Select(ToDto).ToList();

    public async Task<Result> ResolveDiscrepancyAsync(int discrepancyId, int adminId, ResolveDiscrepancyRequest request, CancellationToken ct = default)
    {
        var resolution = request.Resolution?.Trim() ?? "";
        if (resolution.Length < 5) return Result.Failure("Describe how the student's safety was confirmed.");
        if (resolution.Length > 500) return Result.Failure("Keep the resolution under 500 characters.");
        var d = await _trips.GetDiscrepancyAsync(discrepancyId, ct);
        if (d is null) return Result.Failure("Discrepancy not found.");
        if (d.ResolvedAt is not null) return Result.Failure("This discrepancy is already resolved.");
        d.ResolvedAt = _clock.UtcNow;
        d.ResolvedByAdminId = adminId;
        d.Resolution = resolution;
        _audit.Record(new AuditEvent("TripDiscrepancyResolved", "TripDiscrepancy", discrepancyId,
            $"Trip {d.BusTripId}: on-board discrepancy resolved") { StudentId = d.StudentId, ActorAdminId = adminId, Reason = resolution });
        await _trips.SaveChangesAsync(ct);
        return Result.Success();
    }

    private async Task<AdminTripDto> ToAdminDtoAsync(BusTrip t, CancellationToken ct)
    {
        var handovers = await _trips.ListHandoversAsync(t.BusTripId, ct);
        var discrepancies = (await _trips.GetDiscrepanciesAsync(t.BusTripId, ct)).Select(ToDto).ToList();
        var trip = new TripDto(t.BusTripId, t.BusId, t.Bus?.BusNumber ?? "", t.RouteId, t.Route?.RouteName, t.DriverId, t.Direction, t.State,
            t.ServiceDate, t.StartedAt, t.PausedAt, t.EndedAt, t.OnboardAtEnd, discrepancies);
        return new AdminTripDto(trip, t.Driver?.FullName ?? "", t.Driver?.EmployeeCode,
            handovers.Count(h => h.State == HandoverState.Authorized),
            handovers.Count(h => h.State == HandoverState.Rejected),
            handovers.Count(h => h.State == HandoverState.AwaitingFace));
    }

    private static TripDiscrepancyDto ToDto(TripDiscrepancy d) =>
        new(d.TripDiscrepancyId, d.StudentId, d.Student?.FullName ?? "", d.Kind, d.CreatedAt, d.ResolvedAt, d.Resolution, d.BusTripId, d.ResolvedByAdminId);
}
