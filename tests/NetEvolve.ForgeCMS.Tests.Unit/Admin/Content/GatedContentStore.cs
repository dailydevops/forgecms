namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Wraps a store and holds every read until <see cref="Gate"/> completes, so a test can look at the page while it loads.</summary>
public sealed class GatedContentStore(IContentStore inner) : IContentStore
{
    /// <summary>Gets or sets the task a read waits for; <see langword="null"/> reads at once.</summary>
    public Func<CancellationToken, Task>? Gate { get; set; }

    public async ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (Gate is not null)
        {
            await Gate(ct).ConfigureAwait(false);
        }

        return await inner.GetAsync(path, ct);
    }

    public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct) =>
        inner.QueryAsync(query, ct);

    public ValueTask<ContentItem> SaveAsync(ContentItem item, ContentVersion? expectedVersion, CancellationToken ct) =>
        inner.SaveAsync(item, expectedVersion, ct);

    public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
        inner.DeleteAsync(path, expectedVersion, ct);
}
