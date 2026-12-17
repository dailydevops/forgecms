namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Wraps a store; <see cref="OnQuery"/> may throw or replace the result.</summary>
internal sealed class WrappedStore(IContentStore inner) : IContentStore
{
    internal Func<ContentQuery, PagedResult<ContentItem>, PagedResult<ContentItem>?>? OnQuery { get; set; }

    internal Action<ContentQuery>? BeforeQuery { get; set; }

    public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct) => inner.GetAsync(path, ct);

    public async ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        BeforeQuery?.Invoke(query);
        var result = await inner.QueryAsync(query, ct);
        return OnQuery?.Invoke(query, result) ?? result;
    }

    public ValueTask<ContentItem> SaveAsync(ContentItem item, ContentVersion? expectedVersion, CancellationToken ct) =>
        inner.SaveAsync(item, expectedVersion, ct);

    public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
        inner.DeleteAsync(path, expectedVersion, ct);
}
