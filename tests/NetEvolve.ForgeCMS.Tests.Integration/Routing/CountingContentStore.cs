namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Counts the reads of an <see cref="IContentStore"/>.</summary>
internal sealed class CountingContentStore(IContentStore inner) : IContentStore
{
    private int _gets;
    private int _queries;

    /// <summary>Gets or sets a function that returns an exception to throw for a path, or <see langword="null"/>.</summary>
    internal Func<ContentPath, Exception?>? Fault { get; set; }

    internal int Gets => Volatile.Read(ref _gets);

    internal int Queries => Volatile.Read(ref _queries);

    internal int Reads => Gets + Queries;

    public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Interlocked.Increment(ref _gets);
        if (Fault?.Invoke(path) is { } fault)
        {
            throw fault;
        }

        return inner.GetAsync(path, ct);
    }

    public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Interlocked.Increment(ref _queries);
        return inner.QueryAsync(query, ct);
    }

    public ValueTask<ContentItem> SaveAsync(ContentItem item, ContentVersion? expectedVersion, CancellationToken ct) =>
        inner.SaveAsync(item, expectedVersion, ct);

    public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
        inner.DeleteAsync(path, expectedVersion, ct);
}
