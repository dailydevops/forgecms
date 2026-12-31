namespace NetEvolve.ForgeCMS.Tests.Unit.Messaging;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Authorization;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.Pulse;
using NetEvolve.Pulse.Extensibility;

public class MessagingHandlerTests
{
    private readonly InMemoryContentStore _content = new();
    private readonly InMemoryAssetStore _assets = new();
    private readonly RecordingEventHandler<ContentChanged> _contentEvents = new();
    private readonly RecordingEventHandler<AssetChanged> _assetEvents = new();
    private readonly ServiceProvider _provider;

    public MessagingHandlerTests()
    {
        var services = new ServiceCollection();
        _ = services
            .AddLogging()
            // Test setup: these tests are about the store and event behavior, not about permissions.
            .AddSingleton<ICmsAuthorizer>(FixedRightsAuthorizer.AllowAll)
            .AddSingleton<ICurrentActorService>(new FixedActorService())
            .AddSingleton<IContentStore>(_content)
            .AddSingleton<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>(
                new NetEvolve.ForgeCMS.Tests.Contracts.Routing.InMemoryContentRouteIndex([], [])
            )
            .AddSingleton<IAssetStore>(_assets)
            .AddSingleton<IEventHandler<ContentChanged>>(_contentEvents)
            .AddSingleton<IEventHandler<AssetChanged>>(_assetEvents)
            .AddForgeCms()
            .UseTempAuditDirectory();
        _provider = services.BuildServiceProvider();
    }

    private static ContentItem Item(string path = "docs/a.md", ContentVersion? version = null) =>
        new()
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath(path),
            Title = "A",
            Version = version,
        };

    private async Task<TResult> SendAsync<TCommand, TResult>(TCommand command, CancellationToken ct)
        where TCommand : ICommand<TResult>
    {
        ct.ThrowIfCancellationRequested();
        using var scope = _provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMediator>().SendAsync<TCommand, TResult>(command, ct);
    }

    private async Task SendAsync<TCommand>(TCommand command, CancellationToken ct)
        where TCommand : ICommand
    {
        ct.ThrowIfCancellationRequested();
        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IMediator>().SendAsync(command, ct);
    }

    [Test]
    public async Task SaveContent_New_StoresAndPublishesCreated()
    {
        var saved = await SendAsync<SaveContent, ContentItem>(new SaveContent(Item(), null), default);

        _ = await Assert.That((await _content.GetAsync(saved.Path, default))!.Id).IsEqualTo(saved.Id);
        var e = _contentEvents.Events.Single();
        _ = await Assert.That(e.Kind).IsEqualTo(ChangeKind.Created);
        _ = await Assert.That(e.ContentId).IsEqualTo(saved.Id);
        _ = await Assert.That(e.Path).IsEqualTo(saved.Path);
        _ = await Assert.That(e.Version).IsEqualTo(saved.Version);
    }

    [Test]
    public async Task SaveContent_Existing_PublishesUpdated()
    {
        var first = await _content.SaveAsync(Item(), null, default);

        var saved = await SendAsync<SaveContent, ContentItem>(
            new SaveContent(first with { Title = "B" }, first.Version),
            default
        );

        var e = _contentEvents.Events.Single();
        _ = await Assert.That(e.Kind).IsEqualTo(ChangeKind.Updated);
        _ = await Assert.That(e.Version).IsEqualTo(saved.Version);
    }

    [Test]
    public async Task SaveContent_SetsLastModifiedByFromTheActor_IgnoringTheClientValue()
    {
        var saved = await SendAsync<SaveContent, ContentItem>(
            new SaveContent(Item() with { LastModifiedById = "forged" }, null),
            default
        );

        _ = await Assert.That(saved.LastModifiedById).IsEqualTo("test-user");
    }

    [Test]
    public async Task SaveContent_Conflict_ThrowsAndPublishesNothing()
    {
        _ = await _content.SaveAsync(Item(), null, default);

        _ = await Assert
            .That(async () => await SendAsync<SaveContent, ContentItem>(new SaveContent(Item(), null), default))
            .Throws<ContentConflictException>();
        _ = await Assert.That(_contentEvents.Events).IsEmpty();
    }

    [Test]
    public async Task DeleteContent_RemovesAndPublishesDeletedWithId()
    {
        var saved = await _content.SaveAsync(Item(), null, default);

        await SendAsync(new DeleteContent(saved.Path, saved.Version!.Value), default);

        _ = await Assert.That(await _content.GetAsync(saved.Path, default)).IsNull();
        var e = _contentEvents.Events.Single();
        _ = await Assert.That(e.Kind).IsEqualTo(ChangeKind.Deleted);
        _ = await Assert.That(e.ContentId).IsEqualTo(saved.Id);
        _ = await Assert.That(e.Version).IsNull();
    }

    [Test]
    public async Task DeleteContent_Missing_ThrowsStoreExceptionAndPublishesNothing()
    {
        _ = await Assert
            .That(async () =>
                await SendAsync(new DeleteContent(new ContentPath("docs/x.md"), new ContentVersion("v")), default)
            )
            .Throws<ContentNotFoundException>();
        _ = await Assert.That(_contentEvents.Events).IsEmpty();
    }

    [Test]
    public async Task DeleteContent_Conflict_ThrowsAndPublishesNothing()
    {
        var saved = await _content.SaveAsync(Item(), null, default);

        _ = await Assert
            .That(async () => await SendAsync(new DeleteContent(saved.Path, new ContentVersion("stale")), default))
            .Throws<ContentConflictException>();
        _ = await Assert.That(_contentEvents.Events).IsEmpty();
    }

    private static SaveAsset NewAsset(AssetVersion? expected = null) =>
        new(
            new AssetPath("media/a.png"),
            new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
            "image/png",
            expected
        );

    [Test]
    public async Task SaveAsset_New_StoresAndPublishesCreated()
    {
        var info = await SendAsync<SaveAsset, AssetInfo>(NewAsset(), default);

        var e = _assetEvents.Events.Single();
        _ = await Assert.That(e.Kind).IsEqualTo(ChangeKind.Created);
        _ = await Assert.That(e.AssetId).IsEqualTo(info.Id);
        _ = await Assert.That(e.Path).IsEqualTo(info.Path);
        _ = await Assert.That(e.Version).IsEqualTo(info.Version);
    }

    [Test]
    public async Task SaveAsset_Existing_PublishesUpdated()
    {
        var first = await SendAsync<SaveAsset, AssetInfo>(NewAsset(), default);

        var info = await SendAsync<SaveAsset, AssetInfo>(NewAsset(first.Version), default);

        _ = await Assert.That(_assetEvents.Events.Count).IsEqualTo(2);
        _ = await Assert.That(_assetEvents.Events[1].Kind).IsEqualTo(ChangeKind.Updated);
        _ = await Assert.That(_assetEvents.Events[1].Version).IsEqualTo(info.Version);
    }

    [Test]
    public async Task SaveAsset_Conflict_ThrowsAndPublishesNothing()
    {
        _ = await _assets.SaveAsync(new AssetPath("media/a.png"), new MemoryStream([1]), "image/png", null, default);

        _ = await Assert
            .That(async () => await SendAsync<SaveAsset, AssetInfo>(NewAsset(), default))
            .Throws<AssetConflictException>();
        _ = await Assert.That(_assetEvents.Events).IsEmpty();
    }

    [Test]
    public async Task DeleteAsset_RemovesAndPublishesDeletedWithId()
    {
        var info = await _assets.SaveAsync(
            new AssetPath("img/a.png"),
            new MemoryStream([1]),
            "image/png",
            null,
            default
        );

        await SendAsync(new DeleteAsset(info.Path, info.Version), default);

        _ = await Assert.That(await _assets.GetAsync(info.Path, default)).IsNull();
        var e = _assetEvents.Events.Single();
        _ = await Assert.That(e.Kind).IsEqualTo(ChangeKind.Deleted);
        _ = await Assert.That(e.AssetId).IsEqualTo(info.Id);
        _ = await Assert.That(e.Version).IsNull();
    }

    [Test]
    public async Task DeleteAsset_Missing_ThrowsStoreExceptionAndPublishesNothing()
    {
        _ = await Assert
            .That(async () =>
                await SendAsync(new DeleteAsset(new AssetPath("img/x.png"), new AssetVersion("v")), default)
            )
            .Throws<AssetNotFoundException>();
        _ = await Assert.That(_assetEvents.Events).IsEmpty();
    }

    [Test]
    public async Task DeleteAsset_Conflict_ThrowsAndPublishesNothing()
    {
        var info = await _assets.SaveAsync(
            new AssetPath("img/a.png"),
            new MemoryStream([1]),
            "image/png",
            null,
            default
        );

        _ = await Assert
            .That(async () => await SendAsync(new DeleteAsset(info.Path, new AssetVersion("stale")), default))
            .Throws<AssetConflictException>();
        _ = await Assert.That(_assetEvents.Events).IsEmpty();
    }

    [Test]
    public async Task AddForgeCms_CalledTwiceAlongsideHostPulse_StillResolves()
    {
        var services = new ServiceCollection();
        _ = services
            .AddLogging()
            .AddSingleton<IContentStore>(_content)
            .AddSingleton<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>(
                new NetEvolve.ForgeCMS.Tests.Contracts.Routing.InMemoryContentRouteIndex([], [])
            )
            .AddSingleton<IAssetStore>(_assets);
        _ = services.AddPulse();
        _ = services.AddForgeCms().UseTempAuditDirectory();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        _ = await Assert.That(scope.ServiceProvider.GetRequiredService<IMediator>()).IsNotNull();
    }
}
