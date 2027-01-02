namespace NetEvolve.ForgeCMS.Tests.Unit.Audit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Audit;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Authorization;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Plugins;
using NetEvolve.Pulse.Extensibility;

/// <summary>The write commands and the events of the file system end up as audit entries.</summary>
public sealed class AuditRecorderTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2031, 5, 6, 7, 8, 9, TimeSpan.Zero);

    private readonly InMemoryContentStore _content = new();
    private readonly InMemoryAssetStore _assets = new();
    private readonly FakeTimeProvider _time = new(Now);
    private readonly ListLoggerProvider _logs = new();
    private readonly FixedActorService _actor = new(new CmsActor("user-me"));
    private ServiceProvider? _provider;

    public void Dispose()
    {
        _provider?.Dispose();
        _logs.Dispose();
    }

    private IAuditStore Build(ICmsAuthorizer? authorizer = null, IAuditStore? store = null)
    {
        var services = new ServiceCollection();
        _ = services
            .AddLogging(b => b.AddProvider(_logs))
            .AddSingleton<IContentStore>(_content)
            .AddSingleton<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>(
                new NetEvolve.ForgeCMS.Tests.Contracts.Routing.InMemoryContentRouteIndex([], [])
            )
            .AddSingleton<IAssetStore>(_assets)
            .AddSingleton<TimeProvider>(_time)
            .AddSingleton(authorizer ?? FixedRightsAuthorizer.AllowAll)
            .AddSingleton<ICurrentActorService>(_actor);
        if (store is not null)
        {
            _ = services.AddSingleton(store);
        }

        _ = services.AddForgeCms().UseTempAuditDirectory();
        _provider = services.BuildServiceProvider();
        return _provider.GetRequiredService<IAuditStore>();
    }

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

    private async Task PublishAsync<TEvent>(TEvent message)
        where TEvent : IEvent
    {
        using var scope = _provider!.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IMediator>().PublishAsync(message, default);
    }

    private static async Task<IReadOnlyList<AuditEntry>> AllAsync(IAuditStore store) =>
        (await store.ReadAsync(new AuditQuery(AuditQuery.MaxPageSize), default)).Entries;

    private static ContentItem Item(string path = "docs/a.md") =>
        new()
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath(path),
            Title = "A",
            Draft = true,
        };

    private static SaveAsset NewAsset() =>
        new(
            new AssetPath("media/a.png"),
            new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
            "image/png",
            null
        );

    [Test]
    public async Task SaveContent_CreateThenUpdate_RecordsOneEntryEach()
    {
        var store = Build();

        var created = await SendAsync<SaveContent, ContentItem>(new SaveContent(Item(), null));
        _time.Advance(TimeSpan.FromMinutes(1));
        var updated = await SendAsync<SaveContent, ContentItem>(
            new SaveContent(created with { Title = "B" }, created.Version)
        );

        var entries = await AllAsync(store);
        _ = await Assert.That(entries.Count).IsEqualTo(2);
        _ = await Assert.That(entries[0].Action).IsEqualTo(AuditAction.Updated);
        _ = await Assert.That(entries[0].Version).IsEqualTo(updated.Version!.Value.Value);
        _ = await Assert.That(entries[0].Timestamp).IsEqualTo(Now.AddMinutes(1));
        _ = await Assert.That(entries[1].Action).IsEqualTo(AuditAction.Created);
        _ = await Assert.That(entries[1].Version).IsEqualTo(created.Version!.Value.Value);
        _ = await Assert.That(entries[1].Timestamp).IsEqualTo(Now);
        foreach (var e in entries)
        {
            _ = await Assert.That(e.SubjectId).IsEqualTo("user-me");
            _ = await Assert.That(e.Source).IsEqualTo(AuditSource.Admin);
            _ = await Assert.That(e.TargetType).IsEqualTo(AuditTargetType.Content);
            _ = await Assert.That(e.Target).IsEqualTo("docs/a.md");
            _ = await Assert.That(e.TargetId).IsEqualTo(created.Id.ToString());
        }
    }

    [Test]
    public async Task DeleteContent_RecordsDeletedWithoutVersion()
    {
        var store = Build();
        var saved = await SendAsync<SaveContent, ContentItem>(new SaveContent(Item(), null));

        await SendAsync(new DeleteContent(saved.Path, saved.Version!.Value));

        var newest = (await AllAsync(store))[0];
        _ = await Assert.That(newest.Action).IsEqualTo(AuditAction.Deleted);
        _ = await Assert.That(newest.Version).IsNull();
        _ = await Assert.That(newest.SubjectId).IsEqualTo("user-me");
        _ = await Assert.That(newest.Target).IsEqualTo("docs/a.md");
    }

    [Test]
    public async Task SaveAndDeleteAsset_RecordOneEntryEach()
    {
        var store = Build();

        var info = await SendAsync<SaveAsset, AssetInfo>(NewAsset());
        await SendAsync(new DeleteAsset(info.Path, info.Version));

        var entries = await AllAsync(store);
        _ = await Assert.That(entries.Count).IsEqualTo(2);
        _ = await Assert.That(entries[1].Action).IsEqualTo(AuditAction.Created);
        _ = await Assert.That(entries[1].TargetType).IsEqualTo(AuditTargetType.Asset);
        _ = await Assert.That(entries[1].Target).IsEqualTo("media/a.png");
        _ = await Assert.That(entries[1].TargetId).IsEqualTo(info.Id.ToString());
        _ = await Assert.That(entries[1].Version).IsEqualTo(info.Version.Value);
        _ = await Assert.That(entries[1].SubjectId).IsEqualTo("user-me");
        _ = await Assert.That(entries[0].Action).IsEqualTo(AuditAction.Deleted);
        _ = await Assert.That(entries[0].Version).IsNull();
    }

    [Test]
    public async Task RefusedCommands_RecordNothing()
    {
        var store = Build(new FixedRightsAuthorizer([]));

        _ = await Assert
            .That(async () =>
                await SendAsync(new DeleteContent(new ContentPath("docs/none.md"), new ContentVersion("v")))
            )
            .Throws<PermissionDeniedException>();
        _ = await Assert
            .That(async () => await SendAsync<SaveAsset, AssetInfo>(NewAsset()))
            .Throws<PermissionDeniedException>();

        _ = await Assert.That((await AllAsync(store)).Count).IsEqualTo(0);
    }

    [Test]
    public async Task FileSystemEvents_HaveSourceFileSystemAndNoSubject()
    {
        var store = Build();

        await PublishAsync(
            new ContentChanged
            {
                ContentId = ContentId.New(),
                Path = new ContentPath("docs/x.md"),
                Kind = ChangeKind.Created,
                Version = new ContentVersion("v9"),
            }
        );
        await PublishAsync(
            new AssetChanged
            {
                AssetId = AssetId.New(),
                Path = new AssetPath("media/x.png"),
                Kind = ChangeKind.Deleted,
            }
        );

        var entries = await AllAsync(store);
        _ = await Assert.That(entries.Count).IsEqualTo(2);
        _ = await Assert.That(entries.All(e => e.Source == AuditSource.FileSystem && e.SubjectId is null)).IsTrue();
        _ = await Assert.That(entries[1].Version).IsEqualTo("v9");
    }

    [Test]
    [Arguments(ChangeKind.Created, AuditAction.Created)]
    [Arguments(ChangeKind.Updated, AuditAction.Updated)]
    [Arguments(ChangeKind.Deleted, AuditAction.Deleted)]
    public async Task SettingsChange_WithoutSubject_IsFileSystem(ChangeKind kind, AuditAction action)
    {
        var store = Build();

        await PublishAsync(new SiteConfigurationChanged { Kind = kind });

        var entry = (await AllAsync(store)).Single();
        _ = await Assert.That(entry.Action).IsEqualTo(action);
        _ = await Assert.That(entry.Source).IsEqualTo(AuditSource.FileSystem);
        _ = await Assert.That(entry.SubjectId).IsNull();
        _ = await Assert.That(entry.TargetType).IsEqualTo(AuditTargetType.Settings);
        _ = await Assert.That(entry.Target).IsEqualTo("forgecms.yaml");
        _ = await Assert.That(entry.TargetId).IsNull();
        _ = await Assert.That(entry.Version).IsNull();
    }

    [Test]
    public async Task SettingsChange_WithSubject_IsRecordedAsAdmin()
    {
        var store = Build();

        await PublishAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated, SubjectId = "user-me" });

        var entry = (await AllAsync(store)).Single();
        _ = await Assert.That(entry.Source).IsEqualTo(AuditSource.Admin);
        _ = await Assert.That(entry.SubjectId).IsEqualTo("user-me");
        _ = await Assert.That(entry.TargetType).IsEqualTo(AuditTargetType.Settings);
    }

    [Test]
    public async Task ReplayedEvents_RecordNothing()
    {
        var store = Build();

        await PublishAsync(
            new ContentChanged
            {
                ContentId = ContentId.New(),
                Path = new ContentPath("docs/x.md"),
                Kind = ChangeKind.Updated,
                Version = new ContentVersion("v9"),
                IsReplayed = true,
            }
        );
        await PublishAsync(
            new AssetChanged
            {
                AssetId = AssetId.New(),
                Path = new AssetPath("media/x.png"),
                Kind = ChangeKind.Deleted,
                IsReplayed = true,
            }
        );
        await PublishAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated, IsReplayed = true });

        _ = await Assert.That((await AllAsync(store)).Count).IsEqualTo(0);
    }

    [Test]
    [Arguments("a\nb")]
    [Arguments("a\r\nb")]
    [Arguments("a b")]
    [Arguments("a\u2028b")]
    public async Task HostileSubject_ProducesNoEntry_AndTheDispatcherLogsIt(string subject)
    {
        var store = Build();

        await PublishAsync(
            new ContentChanged
            {
                ContentId = ContentId.New(),
                Path = new ContentPath("docs/x.md"),
                Kind = ChangeKind.Updated,
                SubjectId = subject,
            }
        );

        _ = await Assert.That((await AllAsync(store)).Count).IsEqualTo(0);
        _ = await Assert
            .That(
                _logs.Entries.Count(e =>
                    e.Level == LogLevel.Error && e.Message.Contains(nameof(AuditRecorder), StringComparison.Ordinal)
                )
            )
            .IsEqualTo(1);
        _ = await Assert.That(_logs.Entries.Any(e => e.Message.Contains(subject, StringComparison.Ordinal))).IsFalse();
    }

    private sealed class FailingStore : IAuditStore
    {
        public ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken) =>
            throw new IOException("disk full");

        public ValueTask<AuditPage> ReadAsync(AuditQuery query, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AuditPage([], false));
    }

    [Test]
    public async Task FailingStore_DoesNotFailTheCommand_AndIsLogged()
    {
        _ = Build(store: new FailingStore());

        var saved = await SendAsync<SaveContent, ContentItem>(new SaveContent(Item(), null));

        _ = await Assert.That(saved.Path.Value).IsEqualTo("docs/a.md");
        _ = await Assert
            .That(
                _logs.Entries.Count(e =>
                    e.Level == LogLevel.Error && e.Message.Contains(nameof(AuditRecorder), StringComparison.Ordinal)
                )
            )
            .IsEqualTo(1);
    }

    [Test]
    public async Task HostStore_WinsOverTheInMemoryFallback()
    {
        var host = new InMemoryAuditStore();

        var resolved = Build(store: host);

        _ = await Assert.That(resolved).IsSameReferenceAs(host);
    }

    [Test]
    public async Task WithoutHostStore_TheFileStoreIsRegistered()
    {
        var resolved = Build();

        _ = await Assert.That(resolved).IsTypeOf<FileAuditStore>();
    }

    [Test]
    public async Task HostStoreRegisteredAfterAddForgeCms_IsTheOneUsed()
    {
        var services = new ServiceCollection();
        var host = new InMemoryAuditStore();
        _ = services.AddLogging().AddForgeCms().UseTempAuditDirectory().Services.AddSingleton<IAuditStore>(host);
        await using var provider = services.BuildServiceProvider();

        _ = await Assert.That(provider.GetRequiredService<IAuditStore>()).IsSameReferenceAs(host);
    }
}
