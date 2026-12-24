namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Dashboard;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;

internal sealed class RecordingContentStore(bool fail = false) : IContentStore
{
    public InMemoryContentStore Inner { get; } = new();

    public List<ContentQuery> Queries { get; } = [];

    public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct) => Inner.GetAsync(path, ct);

    public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Queries.Add(query);
        return fail ? throw new InvalidOperationException("secret-content-detail") : Inner.QueryAsync(query, ct);
    }

    public ValueTask<ContentItem> SaveAsync(ContentItem item, ContentVersion? expectedVersion, CancellationToken ct) =>
        throw new InvalidOperationException("The dashboard must never write.");

    public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
        throw new InvalidOperationException("The dashboard must never write.");
}
