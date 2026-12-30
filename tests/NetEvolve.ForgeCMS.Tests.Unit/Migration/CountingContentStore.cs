namespace NetEvolve.ForgeCMS.Tests.Unit.Migration;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Delegates to a store and counts writes; optionally throws on a write.</summary>
internal sealed class CountingContentStore(IContentStore inner, bool throwOnWrite = false) : IContentStore
{
    public int Writes { get; private set; }

    public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct) => inner.GetAsync(path, ct);

    public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct) =>
        inner.QueryAsync(query, ct);

    public ValueTask<ContentItem> SaveAsync(ContentItem item, ContentVersion? expectedVersion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Writes++;
        return throwOnWrite ? throw new InvalidOperationException("write") : inner.SaveAsync(item, expectedVersion, ct);
    }

    public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Writes++;
        return throwOnWrite
            ? throw new InvalidOperationException("write")
            : inner.DeleteAsync(path, expectedVersion, ct);
    }
}
