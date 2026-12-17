namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Wraps an asset store; <see cref="OnGet"/> may throw or replace the handle.</summary>
internal sealed class WrappedAssetStore(IAssetStore inner) : IAssetStore
{
    internal Func<AssetPath, AssetHandle, AssetHandle?>? OnGet { get; set; }

    internal Action<AssetPath>? BeforeGet { get; set; }

    internal Func<AssetQuery, PagedResult<AssetInfo>, PagedResult<AssetInfo>?>? OnList { get; set; }

    public async ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        BeforeGet?.Invoke(path);
        var handle = await inner.GetAsync(path, ct);
        return handle is null ? null : OnGet?.Invoke(path, handle) ?? handle;
    }

    public async ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result = await inner.ListAsync(query, ct);
        return OnList?.Invoke(query, result) ?? result;
    }

    public ValueTask<AssetInfo> SaveAsync(
        AssetPath path,
        Stream content,
        string contentType,
        AssetVersion? expectedVersion,
        CancellationToken ct
    ) => inner.SaveAsync(path, content, contentType, expectedVersion, ct);

    public ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct) =>
        inner.DeleteAsync(path, expectedVersion, ct);
}
