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
using NetEvolve.Pulse.Extensibility;

/// <summary>The four writing commands, sent directly through the mediator, against the permission rules.</summary>
public sealed class CommandAuthorizationTests : IDisposable
{
    private const string Me = "user-me";
    private const string Other = "user-other";

    private readonly InMemoryContentStore _content = new();
    private readonly InMemoryAssetStore _assets = new();
    private readonly SpyContentStore _spy;
    private readonly RecordingEventHandler<ContentChanged> _contentEvents = new();
    private readonly RecordingEventHandler<AssetChanged> _assetEvents = new();
    private readonly FixedActorService _actor = new(new CmsActor(Me));
    private ServiceProvider? _provider;

    public CommandAuthorizationTests() => _spy = new SpyContentStore(_content);

    public void Dispose() => _provider?.Dispose();

    private void Build(
        ICmsAuthorizer? authorizer,
        bool registerActor = true,
        bool spy = false,
        IAssetStore? assets = null
    )
    {
        var services = new ServiceCollection();
        _ = services
            .AddLogging()
            .AddSingleton<IContentStore>(spy ? _spy : _content)
            .AddSingleton<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>(
                new NetEvolve.ForgeCMS.Tests.Contracts.Routing.InMemoryContentRouteIndex([], [])
            )
            .AddSingleton(assets ?? _assets)
            .AddSingleton<IEventHandler<ContentChanged>>(_contentEvents)
            .AddSingleton<IEventHandler<AssetChanged>>(_assetEvents)
            .AddForgeCms()
            .UseTempAuditDirectory();
        if (authorizer is not null)
        {
            _ = services.AddSingleton(authorizer);
        }

        if (registerActor)
        {
            _ = services.AddSingleton<ICurrentActorService>(_actor);
        }

        _provider = services.BuildServiceProvider();
    }

    private void AsAuthor(bool spy = false) => Build(FixedRightsAuthorizer.ForAuthor(), spy: spy);

    private void AsEditor() => Build(FixedRightsAuthorizer.ForEditor());

    private void AsAdmin() => Build(FixedRightsAuthorizer.AllowAll);

    private async Task<TResult> SendAsync<TCommand, TResult>(TCommand command)
        where TCommand : ICommand<TResult>
    {
        using var scope = _provider!.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<IMediator>()
            .SendAsync<TCommand, TResult>(command, default);
    }

    private async Task SendAsync<TCommand>(TCommand command)
        where TCommand : ICommand
    {
        using var scope = _provider!.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IMediator>().SendAsync(command, default);
    }

    private Task<ContentItem> SaveAsync(ContentItem item, ContentVersion? expected = null) =>
        SendAsync<SaveContent, ContentItem>(new SaveContent(item, expected));

    private static ContentItem Item(
        string path = "docs/a.md",
        bool draft = true,
        string? owner = null,
        IReadOnlyDictionary<string, object?>? metadata = null
    ) =>
        new()
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath(path),
            Title = "A",
            Draft = draft,
            OwnerId = owner,
            Metadata = metadata ?? new Dictionary<string, object?>(),
        };

    private Task<ContentItem> Seed(string path = "docs/a.md", bool draft = true, string? owner = Me) =>
        _content.SaveAsync(Item(path, draft, owner), null, default).AsTask();

    private static SaveAsset NewAsset() =>
        new(
            new AssetPath("media/a.png"),
            new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
            "image/png",
            null
        );

    // --- without authorizer or actor: every writing command is refused, before any store access ---

    [Test]
    public async Task EveryCommand_WithoutAuthorizer_IsRefusedAndTouchesNothing()
    {
        Build(authorizer: null, spy: true);
        var content = await Seed();
        var asset = await _assets.SaveAsync(
            new AssetPath("img/b.png"),
            new MemoryStream([1]),
            "image/png",
            null,
            default
        );
        _spy.Calls.Clear();

        _ = await Assert.That(async () => await SaveAsync(Item("docs/n.md"))).Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SaveAsync(content with { Title = "x" }, content.Version))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SendAsync(new DeleteContent(content.Path, content.Version!.Value)))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SendAsync<SaveAsset, AssetInfo>(NewAsset()))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SendAsync(new DeleteAsset(asset.Path, asset.Version)))
            .Throws<PermissionDeniedException>();

        _ = await Assert.That(_spy.Calls).IsEmpty();
        _ = await Assert.That(await _assets.GetAsync(asset.Path, default)).IsNotNull();
        _ = await Assert.That(_contentEvents.Events).IsEmpty();
        _ = await Assert.That(_assetEvents.Events).IsEmpty();
    }

    [Test]
    public async Task EveryCommand_WithoutActorService_IsRefused()
    {
        Build(FixedRightsAuthorizer.AllowAll, registerActor: false, spy: true);
        await AssertAllRefusedAsync();
    }

    [Test]
    public async Task EveryCommand_ActorServiceAnswersNull_IsRefused()
    {
        Build(FixedRightsAuthorizer.AllowAll, spy: true);
        _actor.Actor = null;
        await AssertAllRefusedAsync();
    }

    [Test]
    public async Task EveryCommand_ActorServiceThrows_IsRefused()
    {
        Build(FixedRightsAuthorizer.AllowAll, spy: true);
        _actor.Failure = new InvalidOperationException("no scope");
        await AssertAllRefusedAsync();
    }

    private async Task AssertAllRefusedAsync()
    {
        var asset = await _assets.SaveAsync(
            new AssetPath("img/b.png"),
            new MemoryStream([1]),
            "image/png",
            null,
            default
        );
        _spy.Calls.Clear();
        _ = await Assert.That(async () => await SaveAsync(Item("docs/n.md"))).Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SendAsync(new DeleteContent(new ContentPath("docs/n.md"), new ContentVersion("v"))))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SendAsync<SaveAsset, AssetInfo>(NewAsset()))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SendAsync(new DeleteAsset(asset.Path, asset.Version)))
            .Throws<PermissionDeniedException>();
        _ = await Assert.That(_spy.Calls).IsEmpty();
        _ = await Assert.That(_contentEvents.Events).IsEmpty();
    }

    // --- without the permission ---

    [Test]
    public async Task EveryCommand_ActorWithoutAnyPermission_IsRefused()
    {
        Build(new FixedRightsAuthorizer([]), spy: true);
        await AssertAllRefusedAsync();
    }

    [Test]
    public async Task DeleteAsset_AuthorLevel_IsRefusedAndAssetStays()
    {
        AsAuthor();
        var asset = await _assets.SaveAsync(
            new AssetPath("img/b.png"),
            new MemoryStream([1]),
            "image/png",
            null,
            default
        );

        _ = await Assert
            .That(async () => await SendAsync(new DeleteAsset(asset.Path, asset.Version)))
            .Throws<PermissionDeniedException>();
        _ = await Assert.That(await _assets.GetAsync(asset.Path, default)).IsNotNull();
    }

    [Test]
    public async Task SaveAsset_WithoutUploadRight_IsRefused()
    {
        Build(new FixedRightsAuthorizer([CmsRight.CreateDraft, CmsRight.EditOwn]));

        _ = await Assert
            .That(async () => await SendAsync<SaveAsset, AssetInfo>(NewAsset()))
            .Throws<PermissionDeniedException>();
        _ = await Assert.That(await _assets.GetAsync(new AssetPath("media/a.png"), default)).IsNull();
    }

    // --- escalation attempts of an author-level actor ---

    [Test]
    public async Task Author_CreatesDraft_OwnerIsTheActorAndEventCarriesIt()
    {
        AsAuthor();

        var saved = await SaveAsync(Item());

        _ = await Assert.That(saved.OwnerId).IsEqualTo(Me);
        _ = await Assert.That((await _content.GetAsync(saved.Path, default))!.OwnerId).IsEqualTo(Me);
        _ = await Assert.That(_contentEvents.Events.Single().SubjectId).IsEqualTo(Me);
    }

    [Test]
    public async Task Author_ForgedOwnerOnCreate_IsIgnored()
    {
        AsAuthor();

        var saved = await SaveAsync(Item(owner: Other));

        _ = await Assert.That(saved.OwnerId).IsEqualTo(Me);
    }

    [Test]
    public async Task Author_CreatePublished_IsRefused()
    {
        AsAuthor(spy: true);

        _ = await Assert.That(async () => await SaveAsync(Item(draft: false))).Throws<PermissionDeniedException>();
        _ = await Assert.That(await _content.GetAsync(new ContentPath("docs/a.md"), default)).IsNull();
    }

    [Test]
    public async Task Author_UpdateOwnDraft_KeepsOwnerAndStaysDraft()
    {
        AsAuthor();
        var own = await Seed();

        var saved = await SaveAsync(own with { Title = "B", OwnerId = Other }, own.Version);

        _ = await Assert.That(saved.OwnerId).IsEqualTo(Me);
        _ = await Assert.That(saved.Title).IsEqualTo("B");
        _ = await Assert.That(_contentEvents.Events.Single().Kind).IsEqualTo(ChangeKind.Updated);
    }

    [Test]
    public async Task Author_PublishOwnDraft_IsRefused()
    {
        AsAuthor();
        var own = await Seed();

        _ = await Assert
            .That(async () => await SaveAsync(own with { Draft = false }, own.Version))
            .Throws<PermissionDeniedException>();
        _ = await Assert.That((await _content.GetAsync(own.Path, default))!.Draft).IsTrue();
    }

    [Test]
    public async Task Author_EditPublishedOwnContent_IsRefused()
    {
        AsAuthor();
        var published = await Seed(draft: false);

        _ = await Assert
            .That(async () => await SaveAsync(published with { Title = "B" }, published.Version))
            .Throws<PermissionDeniedException>();
        _ = await Assert.That((await _content.GetAsync(published.Path, default))!.Title).IsEqualTo("A");
    }

    [Test]
    public async Task Author_UnpublishingOwnPublishedContent_IsRefused()
    {
        AsAuthor();
        var published = await Seed(draft: false);

        _ = await Assert
            .That(async () => await SaveAsync(published with { Draft = true }, published.Version))
            .Throws<PermissionDeniedException>();
    }

    [Test]
    public async Task Author_EditForeignDraft_IsRefused()
    {
        AsAuthor();
        var foreign = await Seed(owner: Other);

        _ = await Assert
            .That(async () => await SaveAsync(foreign with { Title = "B" }, foreign.Version))
            .Throws<PermissionDeniedException>();
        _ = await Assert.That((await _content.GetAsync(foreign.Path, default))!.Title).IsEqualTo("A");
    }

    [Test]
    public async Task Author_EditOwnerlessDraft_IsRefused()
    {
        AsAuthor();
        var ownerless = await Seed(owner: null);

        _ = await Assert
            .That(async () => await SaveAsync(ownerless with { Title = "B" }, ownerless.Version))
            .Throws<PermissionDeniedException>();
    }

    [Test]
    public async Task Author_ClaimingOwnerlessDraftThroughForgedOwner_IsRefused()
    {
        AsAuthor();
        var ownerless = await Seed(owner: null);

        _ = await Assert
            .That(async () => await SaveAsync(ownerless with { OwnerId = Me }, ownerless.Version))
            .Throws<PermissionDeniedException>();
        _ = await Assert.That((await _content.GetAsync(ownerless.Path, default))!.OwnerId).IsNull();
    }

    [Test]
    public async Task Author_CreateOverExistingItem_IsRefusedAndKeepsIt()
    {
        AsAuthor();
        var foreign = await Seed(owner: Other);

        _ = await Assert
            .That(async () => await SaveAsync(Item(foreign.Path.Value)))
            .Throws<PermissionDeniedException>();
        _ = await Assert.That((await _content.GetAsync(foreign.Path, default))!.OwnerId).IsEqualTo(Other);
    }

    [Test]
    public async Task Author_UpdateWhereExactPathIsNotFound_IsRefused()
    {
        // On a case-insensitive file system "docs/A.md" can hit the existing "docs/a.md" that the ordinal lookup does not find.
        AsAuthor();
        var existing = await Seed(owner: Other);

        _ = await Assert
            .That(async () => await SaveAsync(Item("docs/A.md") with { Version = existing.Version }, existing.Version))
            .Throws<PermissionDeniedException>();
    }

    [Test]
    [Arguments("docs/_index.md")]
    [Arguments("docs/_Index.md")]
    [Arguments("docs/_INDEX.md")]
    [Arguments("docs/sub/_index.md")]
    public async Task Author_SectionFile_IsRefusedInEveryCase(string path)
    {
        AsAuthor();

        _ = await Assert.That(async () => await SaveAsync(Item(path))).Throws<PermissionDeniedException>();
        _ = await Assert.That(await _content.GetAsync(new ContentPath(path), default)).IsNull();
    }

    [Test]
    [Arguments("cascade")]
    [Arguments("slot")]
    [Arguments("permalink")]
    [Arguments("owner")]
    [Arguments("author")]
    [Arguments("authors")]
    [Arguments("Cascade")]
    [Arguments("PERMALINK")]
    [Arguments("Owner")]
    [Arguments("AUTHORS")]
    public async Task Author_ReservedMetadataKey_IsRefusedOnCreateAndUpdate(string key)
    {
        AsAuthor();
        var metadata = new Dictionary<string, object?> { [key] = "x" };
        var own = await Seed();

        _ = await Assert
            .That(async () => await SaveAsync(Item("docs/n.md", metadata: metadata)))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SaveAsync(own with { Metadata = metadata }, own.Version))
            .Throws<PermissionDeniedException>();
        _ = await Assert.That(await _content.GetAsync(new ContentPath("docs/n.md"), default)).IsNull();
    }

    [Test]
    public async Task Author_OrdinaryMetadata_IsAccepted()
    {
        AsAuthor();

        var saved = await SaveAsync(Item(metadata: new Dictionary<string, object?> { ["tags"] = "x" }));

        _ = await Assert.That(saved.Metadata["tags"]).IsEqualTo("x");
    }

    [Test]
    public async Task Author_DeleteOwnDraft_Succeeds()
    {
        AsAuthor();
        var own = await Seed();

        await SendAsync(new DeleteContent(own.Path, own.Version!.Value));

        _ = await Assert.That(await _content.GetAsync(own.Path, default)).IsNull();
        var e = _contentEvents.Events.Single();
        _ = await Assert.That(e.Kind).IsEqualTo(ChangeKind.Deleted);
        _ = await Assert.That(e.SubjectId).IsEqualTo(Me);
    }

    [Test]
    public async Task Author_DeleteForeignOwnerlessOrPublishedContent_IsRefused()
    {
        AsAuthor();
        var foreign = await Seed("docs/f.md", owner: Other);
        var ownerless = await Seed("docs/o.md", owner: null);
        var published = await Seed("docs/p.md", draft: false);
        var missing = new ContentPath("docs/none.md");

        _ = await Assert
            .That(async () => await SendAsync(new DeleteContent(foreign.Path, foreign.Version!.Value)))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SendAsync(new DeleteContent(ownerless.Path, ownerless.Version!.Value)))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SendAsync(new DeleteContent(published.Path, published.Version!.Value)))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SendAsync(new DeleteContent(missing, new ContentVersion("v"))))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That((await _content.QueryAsync(new ContentQuery("docs", 10, IncludeDrafts: true), default)).TotalCount)
            .IsEqualTo(3);
    }

    [Test]
    public async Task Author_UploadsAsset_EventCarriesSubject()
    {
        AsAuthor();

        var info = await SendAsync<SaveAsset, AssetInfo>(NewAsset());

        _ = await Assert.That(await _assets.GetAsync(info.Path, default)).IsNotNull();
        _ = await Assert.That(_assetEvents.Events.Single().SubjectId).IsEqualTo(Me);
    }

    private static SaveAsset Replacement(string path = "media/a.png", AssetVersion? expected = null) =>
        new(
            new AssetPath(path),
            new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
            "image/png",
            expected
        );

    private async Task<AssetInfo> SeedAssetAsync(string path = "media/a.png") =>
        await _assets.SaveAsync(new AssetPath(path), new MemoryStream([1]), "image/png", null, default);

    private async Task AssertBytesUnchangedAsync(CancellationToken ct, string path = "media/a.png")
    {
        ct.ThrowIfCancellationRequested();
        var handle = (await _assets.GetAsync(new AssetPath(path), default))!;
        using var buffer = new MemoryStream();
        await using var stream = await handle.OpenReadAsync(default);
        await stream.CopyToAsync(buffer);
        _ = await Assert.That(buffer.ToArray()).IsEquivalentTo(new byte[] { 1 });
    }

    [Test]
    public async Task Author_ReplacesExistingAsset_IsRefusedAndBytesStay(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        AsAuthor();
        var existing = await SeedAssetAsync();

        // without and with an expected version
        _ = await Assert
            .That(async () => await SendAsync<SaveAsset, AssetInfo>(Replacement()))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SendAsync<SaveAsset, AssetInfo>(Replacement(expected: existing.Version)))
            .Throws<PermissionDeniedException>();

        await AssertBytesUnchangedAsync(ct);
        _ = await Assert.That(_assetEvents.Events).IsEmpty();
    }

    [Test]
    public async Task Author_UpdateWithExpectedVersionWhereExactPathIsNotFound_IsRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        AsAuthor();
        var existing = await SeedAssetAsync();

        _ = await Assert
            .That(async () => await SendAsync<SaveAsset, AssetInfo>(Replacement("media/A.png", existing.Version)))
            .Throws<PermissionDeniedException>();
        await AssertBytesUnchangedAsync(ct);
    }

    [Test]
    public async Task Author_CreatesAssetInAnotherSpellingOfAnExistingOne_IsRefusedAsPermission(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // The store of a case-insensitive file system hits the existing file with the other spelling and reports a conflict.
        Build(FixedRightsAuthorizer.ForAuthor(), assets: new CaseInsensitiveAssetStore(_assets));
        _ = await SeedAssetAsync();

        _ = await Assert
            .That(async () => await SendAsync<SaveAsset, AssetInfo>(Replacement("media/A.png")))
            .Throws<PermissionDeniedException>();
        await AssertBytesUnchangedAsync(ct);
    }

    [Test]
    public async Task Editor_ReplacesExistingAsset_IsAllowed()
    {
        AsEditor();
        var existing = await SeedAssetAsync();

        var info = await SendAsync<SaveAsset, AssetInfo>(Replacement(expected: existing.Version));

        _ = await Assert.That(info.Version).IsNotEqualTo(existing.Version);
        _ = await Assert.That(_assetEvents.Events.Single().Kind).IsEqualTo(ChangeKind.Updated);
    }

    [Test]
    public async Task Editor_CreateOverExistingWithoutVersion_StaysAConflictOfTheStore()
    {
        AsEditor();
        _ = await SeedAssetAsync();

        _ = await Assert
            .That(async () => await SendAsync<SaveAsset, AssetInfo>(Replacement()))
            .Throws<AssetConflictException>();
    }

    // Answers like a case-insensitive file system: the exact lookup is ordinal, a write finds a file in another spelling.
    private sealed class CaseInsensitiveAssetStore(InMemoryAssetStore inner) : IAssetStore
    {
        public ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct) => inner.GetAsync(path, ct);

        public ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct) =>
            inner.ListAsync(query, ct);

        public ValueTask<AssetInfo> SaveAsync(
            AssetPath path,
            Stream content,
            string contentType,
            AssetVersion? expectedVersion,
            CancellationToken ct
        ) =>
            string.Equals(path.Value, "media/a.png", StringComparison.Ordinal)
                ? inner.SaveAsync(path, content, contentType, expectedVersion, ct)
                : throw new AssetConflictException(path);

        public ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct) =>
            inner.DeleteAsync(path, expectedVersion, ct);
    }

    // --- editor and admin ---

    [Test]
    public async Task Editor_PublishesAndEditsForeignAndOwnerlessContent_OwnerStaysUntouched()
    {
        AsEditor();
        var foreign = await Seed("docs/f.md", owner: Other);
        var ownerless = await Seed("docs/o.md", owner: null);

        var published = await SaveAsync(foreign with { Draft = false, OwnerId = Me }, foreign.Version);
        var edited = await SaveAsync(ownerless with { Title = "B" }, ownerless.Version);

        _ = await Assert.That(published.OwnerId).IsEqualTo(Other);
        _ = await Assert.That(published.Draft).IsFalse();
        _ = await Assert.That(edited.OwnerId).IsNull();
    }

    [Test]
    public async Task Editor_CreatesPublishedItemWithReservedKeysAndSectionFile()
    {
        AsEditor();
        var metadata = new Dictionary<string, object?> { ["cascade"] = "x", ["authors"] = "y" };

        var saved = await SaveAsync(Item("docs/_index.md", draft: false, metadata: metadata));

        _ = await Assert.That(saved.OwnerId).IsEqualTo(Me);
        _ = await Assert.That(saved.Draft).IsFalse();
    }

    [Test]
    [Arguments("publishAt")]
    [Arguments("PUBLISHAT")]
    public async Task Author_PublishAt_IsRefusedOnCreateAndUpdate(string key)
    {
        AsAuthor();
        var metadata = new Dictionary<string, object?> { [key] = "2027-03-01" };
        var own = await Seed();

        _ = await Assert
            .That(async () => await SaveAsync(Item("docs/n.md", metadata: metadata)))
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SaveAsync(own with { Metadata = metadata }, own.Version))
            .Throws<PermissionDeniedException>();
        _ = await Assert.That(await _content.GetAsync(new ContentPath("docs/n.md"), default)).IsNull();
    }

    [Test]
    public async Task Editor_SchedulesPublishedItemWithPublishAt()
    {
        AsEditor();
        var metadata = new Dictionary<string, object?> { ["publishAt"] = "2027-03-01" };

        var saved = await SaveAsync(Item("docs/n.md", draft: false, metadata: metadata));

        _ = await Assert.That(saved.Metadata["publishAt"]).IsEqualTo("2027-03-01");
    }

    [Test]
    public async Task Editor_DeletesForeignContent_Succeeds()
    {
        AsEditor();
        var foreign = await Seed(owner: Other, draft: false);

        await SendAsync(new DeleteContent(foreign.Path, foreign.Version!.Value));

        _ = await Assert.That(await _content.GetAsync(foreign.Path, default)).IsNull();
    }

    [Test]
    public async Task Editor_DeleteMissing_PassesToStoreAndThrowsNotFound()
    {
        AsEditor();

        _ = await Assert
            .That(async () =>
                await SendAsync(new DeleteContent(new ContentPath("docs/none.md"), new ContentVersion("v")))
            )
            .Throws<ContentNotFoundException>();
    }

    [Test]
    public async Task Admin_DeletesAsset_Succeeds()
    {
        AsAdmin();
        var asset = await _assets.SaveAsync(
            new AssetPath("img/b.png"),
            new MemoryStream([1]),
            "image/png",
            null,
            default
        );

        await SendAsync(new DeleteAsset(asset.Path, asset.Version));

        _ = await Assert.That(await _assets.GetAsync(asset.Path, default)).IsNull();
        _ = await Assert.That(_assetEvents.Events.Single().SubjectId).IsEqualTo(Me);
    }

    [Test]
    public async Task Authorizer_ThatThrows_RefusesTheCommand()
    {
        Build(new ThrowingAuthorizer());

        _ = await Assert.That(async () => await SaveAsync(Item())).Throws<PermissionDeniedException>();
    }

    private sealed class ThrowingAuthorizer : ICmsAuthorizer
    {
        public ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct) =>
            throw new InvalidOperationException("boom");
    }

    /// <summary>Records every call so that a test can prove a refused command never reached the store.</summary>
    private sealed class SpyContentStore(IContentStore inner) : IContentStore
    {
        public List<string> Calls { get; } = [];

        public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Calls.Add("Get");
            return inner.GetAsync(path, ct);
        }

        public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Calls.Add("Query");
            return inner.QueryAsync(query, ct);
        }

        public ValueTask<ContentItem> SaveAsync(ContentItem item, ContentVersion? expectedVersion, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Calls.Add("Save");
            return inner.SaveAsync(item, expectedVersion, ct);
        }

        public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Calls.Add("Delete");
            return inner.DeleteAsync(path, expectedVersion, ct);
        }
    }
}
