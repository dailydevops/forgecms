namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Dashboard;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;

internal sealed class RecordingAssetStore(bool fail = false) : IAssetStore
{
    public InMemoryAssetStore Inner { get; } = new();

    public List<AssetQuery> Queries { get; } = [];

    public ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct) => Inner.GetAsync(path, ct);

    public ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Queries.Add(query);
        return fail ? throw new InvalidOperationException("secret-asset-detail") : Inner.ListAsync(query, ct);
    }

    public ValueTask<AssetInfo> SaveAsync(
        AssetPath path,
        Stream content,
        string contentType,
        AssetVersion? expectedVersion,
        CancellationToken ct
    ) => throw new InvalidOperationException("The dashboard must never write.");

    public ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct) =>
        throw new InvalidOperationException("The dashboard must never write.");
}
