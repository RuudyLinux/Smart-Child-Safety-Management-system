using ChildGuard.Application.Interfaces;

namespace ChildGuard.Application.Tests.Fakes;

/// <summary>Keeps every audit entry in memory (queued and immediate alike).</summary>
internal sealed class RecordingAuditTrail : IAuditTrail
{
    public List<AuditEvent> Entries { get; } = new();

    public void Record(AuditEvent entry) => Entries.Add(entry);

    public async Task SaveWithAuditAsync(Func<CancellationToken, Task> save, Func<AuditEvent> describe, CancellationToken ct = default)
    {
        await save(ct);
        Entries.Add(describe());
    }

    public Task RecordNowAsync(AuditEvent entry, CancellationToken ct = default)
    {
        Entries.Add(entry);
        return Task.CompletedTask;
    }
}
