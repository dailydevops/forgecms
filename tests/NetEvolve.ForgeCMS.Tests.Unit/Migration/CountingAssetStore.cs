namespace NetEvolve.ForgeCMS.Tests.Unit.Migration;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Delegates to a store and counts writes; optionally throws on a write.</summary>
internal sealed class CountingAssetStore(IAssetStore inner, bool throwOnWrite = false) : IAssetStore
{
    public int Writes { get; private set; }

    public ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct) => inner.GetAsync(path, ct);

    public ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct) =>
        inner.ListAsync(query, ct);

    public ValueTask<AssetInfo> SaveAsync(
        AssetPath path,
        Stream content,
        string contentType,
        AssetVersion? expectedVersion,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        Writes++;
        return throwOnWrite
            ? throw new InvalidOperationException("write")
            : inner.SaveAsync(path, content, contentType, expectedVersion, ct);
    }

    public ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Writes++;
        return throwOnWrite
            ? throw new InvalidOperationException("write")
            : inner.DeleteAsync(path, expectedVersion, ct);
    }
}
