namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Wraps a store and lets a test interfere with reads, to simulate concurrent writers.</summary>
public sealed class RacingContentStore(IContentStore inner) : IContentStore
{
    /// <summary>Gets or sets a hook that may replace the result of a read.</summary>
    public Func<ContentItem?, ContentItem?>? OnGet { get; set; }

    public async ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var item = await inner.GetAsync(path, ct);
        return OnGet is null ? item : OnGet(item);
    }

    public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct) =>
        inner.QueryAsync(query, ct);

    public ValueTask<ContentItem> SaveAsync(ContentItem item, ContentVersion? expectedVersion, CancellationToken ct) =>
        inner.SaveAsync(item, expectedVersion, ct);

    public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
        inner.DeleteAsync(path, expectedVersion, ct);
}
