namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Assets;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>An asset store that works like the wrapped one until a test makes a call fail.</summary>
internal sealed class FaultyAssetStore(IAssetStore inner) : IAssetStore
{
    public Exception? OnSave { get; set; }

    public Exception? OnList { get; set; }

    public ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct) => inner.GetAsync(path, ct);

    public ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct) =>
        OnList is null ? inner.ListAsync(query, ct) : throw OnList;

    public ValueTask<AssetInfo> SaveAsync(
        AssetPath path,
        Stream content,
        string contentType,
        AssetVersion? expectedVersion,
        CancellationToken ct
    ) => OnSave is null ? inner.SaveAsync(path, content, contentType, expectedVersion, ct) : throw OnSave;

    public ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct) =>
        inner.DeleteAsync(path, expectedVersion, ct);
}
