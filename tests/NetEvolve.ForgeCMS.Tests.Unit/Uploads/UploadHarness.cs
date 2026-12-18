namespace NetEvolve.ForgeCMS.Tests.Unit.Uploads;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Authorization;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.Messaging;
using NetEvolve.ForgeCMS.Tests.Unit.Plugins;
using NetEvolve.Pulse;
using NetEvolve.Pulse.Extensibility;

/// <summary>Sends <c>SaveAsset</c> through the real mediator against a counting store.</summary>
internal sealed class UploadHarness : IDisposable
{
    private readonly ServiceProvider _provider;

    internal UploadHarness(
        Action<ForgeCmsOptions>? configure = null,
        IEnumerable<IUploadScanner>? scanners = null,
        ICmsAuthorizer? authorizer = null
    )
    {
        var services = new ServiceCollection();
        _ = services
            .AddLogging(b => b.AddProvider(Logs))
            .AddSingleton(authorizer ?? FixedRightsAuthorizer.AllowAll)
            .AddSingleton<ICurrentActorService>(new FixedActorService())
            .AddSingleton<IContentStore>(new InMemoryContentStore())
            .AddSingleton<IAssetStore>(Store)
            .AddSingleton<IEventHandler<AssetChanged>>(Events)
            .AddForgeCms(configure)
            .UseTempAuditDirectory();
        foreach (var scanner in scanners ?? [])
        {
            _ = services.AddSingleton(scanner);
        }

        _provider = services.BuildServiceProvider();
    }

    internal ListLoggerProvider Logs { get; } = new();

    internal CountingAssetStore Store { get; } = new();

    internal RecordingEventHandler<AssetChanged> Events { get; } = new();

    internal IServiceProvider Services => _provider;

    internal async Task<AssetInfo> SaveAsync(
        string path,
        byte[] bytes,
        CancellationToken ct,
        string claimedType = "image/png"
    ) => await SaveAsync(path, new MemoryStream(bytes), ct, claimedType);

    internal async Task<AssetInfo> SaveAsync(
        string path,
        Stream content,
        CancellationToken ct,
        string claimedType = "image/png"
    )
    {
        ct.ThrowIfCancellationRequested();
        using var scope = _provider.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<IMediator>()
            .SendAsync<SaveAsset, AssetInfo>(new SaveAsset(new AssetPath(path), content, claimedType, null), ct);
    }

    public void Dispose() => _provider.Dispose();

    internal sealed class CountingAssetStore : IAssetStore
    {
        private readonly InMemoryAssetStore _inner = new();

        internal int SaveCalls { get; private set; }

        internal string? LastContentType { get; private set; }

        internal byte[]? LastBytes { get; private set; }

        public ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct) => _inner.GetAsync(path, ct);

        public ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct) =>
            _inner.ListAsync(query, ct);

        public async ValueTask<AssetInfo> SaveAsync(
            AssetPath path,
            Stream content,
            string contentType,
            AssetVersion? expectedVersion,
            CancellationToken ct
        )
        {
            ct.ThrowIfCancellationRequested();
            SaveCalls++;
            LastContentType = contentType;
            using var copy = new MemoryStream();
            await content.CopyToAsync(copy, ct);
            LastBytes = copy.ToArray();
            return await _inner.SaveAsync(path, new MemoryStream(LastBytes), contentType, expectedVersion, ct);
        }

        public ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct) =>
            _inner.DeleteAsync(path, expectedVersion, ct);
    }
}
