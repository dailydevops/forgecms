namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Audit;

using NetEvolve.ForgeCMS.Abstractions.Audit;

/// <summary>An audit store double that records every query and answers with a configurable page.</summary>
internal sealed class FakeAuditStore : IAuditStore
{
    public List<AuditQuery> Queries { get; } = [];

    public Func<AuditQuery, AuditPage> Respond { get; set; } = _ => new AuditPage([], false);

    public Exception? Failure { get; set; }

    public ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public ValueTask<AuditPage> ReadAsync(AuditQuery query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Queries.Add(query);
        return Failure is { } failure ? throw failure : ValueTask.FromResult(Respond(query));
    }
}
