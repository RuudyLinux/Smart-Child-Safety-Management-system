using ChildGuard.Application.Common;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Entities;
using ChildGuard.Domain.Enums;

namespace ChildGuard.Application.Tests.Fakes;

internal sealed class FakeEmergencyRepository : IEmergencyRepository
{
    public List<BusEmergency> Items { get; } = new();
    public List<(string Name, string Email)> Admins { get; } = new();

    public Task<BusEmergency?> GetByClientIdAsync(int driverId, string clientReportId, CancellationToken ct = default) =>
        Task.FromResult(Items.FirstOrDefault(e => e.DriverId == driverId && e.ClientReportId == clientReportId));

    public Task<BusEmergency?> GetAsync(int emergencyId, CancellationToken ct = default) =>
        Task.FromResult(Items.FirstOrDefault(e => e.BusEmergencyId == emergencyId));

    public Task<List<BusEmergency>> ListAsync(bool unresolvedOnly, int take, CancellationToken ct = default) =>
        Task.FromResult(Items.Where(e => !unresolvedOnly || e.Status != EmergencyStatus.Resolved).OrderByDescending(e => e.ReceivedAt).Take(take).ToList());

    public Task AddAsync(BusEmergency emergency, CancellationToken ct = default)
    {
        emergency.BusEmergencyId = Items.Count + 1;
        Items.Add(emergency);
        return Task.CompletedTask;
    }

    public Task<List<(string Name, string Email)>> GetActiveAdminContactsAsync(CancellationToken ct = default) => Task.FromResult(Admins.ToList());

    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
}

internal sealed class RecordingEmailSender : IEmailSender
{
    public List<EmailMessage> Sent { get; } = new();
    public HashSet<string> FailFor { get; } = new();

    public Task<Result> SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        if (FailFor.Contains(message.ToEmail)) return Task.FromResult(Result.Failure("smtp down"));
        Sent.Add(message);
        return Task.FromResult(Result.Success());
    }
}
