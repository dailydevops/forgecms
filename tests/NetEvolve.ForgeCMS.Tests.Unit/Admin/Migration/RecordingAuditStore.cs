namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Migration;

using NetEvolve.ForgeCMS.Abstractions.Audit;

/// <summary>An audit store double that keeps the appended entries.</summary>
internal sealed class RecordingAuditStore : IAuditStore
{
    public List<AuditEntry> Entries { get; } = [];

    public Exception? Failure { get; set; }

    public ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Failure is { } failure)
        {
            throw failure;
        }

        Entries.Add(entry);
        return ValueTask.CompletedTask;
    }

    public ValueTask<AuditPage> ReadAsync(AuditQuery query, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}
