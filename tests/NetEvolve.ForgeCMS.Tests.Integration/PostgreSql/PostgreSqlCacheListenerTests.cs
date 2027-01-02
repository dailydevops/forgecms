namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.PostgreSql.Configuration;
using NetEvolve.ForgeCMS.PostgreSql.Notifications;
using NetEvolve.Pulse.Extensibility;
using Npgsql;

/// <summary>How the listener treats unreadable, own, asset and unknown payloads, and what it does after a reconnect.</summary>
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlCacheListenerTests(PostgreSqlFixture postgres)
{
    [Test]
    public async Task Payload_ThatIsNotReadable_ClearsTheWholeCache(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await Host.StartAsync(postgres.Content, ct);

        await NotifyAsync("this is not json", ct);

        _ = await Assert.That(await host.WaitAsync(() => !host.Recorder.Sites.IsEmpty, ct)).IsTrue();
    }

    [Test]
    public async Task Payload_OfAnUnknownType_ClearsTheWholeCache(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await Host.StartAsync(postgres.Content, ct);

        await NotifyAsync(new CacheNotification(Guid.NewGuid(), "x", "", "", ChangeKind.Updated, null).ToJson(), ct);

        _ = await Assert.That(await host.WaitAsync(() => !host.Recorder.Sites.IsEmpty, ct)).IsTrue();
    }

    [Test]
    public async Task Payload_OfAnotherInstanceForAnAsset_IsReplayedAsAssetChanged(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await Host.StartAsync(postgres.Content, ct);
        var id = AssetId.New();

        await NotifyAsync(
            new CacheNotification(Guid.NewGuid(), "a", id.ToString(), "img/x.png", ChangeKind.Updated, "v1").ToJson(),
            ct
        );

        _ = await Assert
            .That(await host.WaitAsync(() => host.Recorder.Assets.Any(a => a.Path.Value == "img/x.png"), ct))
            .IsTrue();
    }

    [Test]
    public async Task Payload_OfTheOwnInstance_IsIgnored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await Host.StartAsync(postgres.Content, ct);
        var own = host.Provider.GetRequiredService<InstanceId>().Value;
        var contentId = ContentId.New().ToString();

        await NotifyAsync(new CacheNotification(own, "c", contentId, "own.md", ChangeKind.Updated, "v1").ToJson(), ct);
        await NotifyAsync(
            new CacheNotification(Guid.NewGuid(), "c", contentId, "other.md", ChangeKind.Updated, "v1").ToJson(),
            ct
        );

        _ = await Assert
            .That(await host.WaitAsync(() => host.Recorder.Contents.Any(c => c.Path.Value == "other.md"), ct))
            .IsTrue();
        _ = await Assert.That(host.Recorder.Contents.Any(c => c.Path.Value == "own.md")).IsFalse();
    }

    [Test]
    public async Task Reconnect_AfterTheConnectionIsLost_ClearsTheWholeCache(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await Host.StartAsync(postgres.Content, ct);
        await using (
            var kill = postgres.Content.CreateCommand(
                "SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity WHERE datname = current_database() AND query LIKE 'LISTEN%' AND pid <> pg_backend_pid()"
            )
        )
        {
            _ = await kill.ExecuteScalarAsync(ct);
        }

        _ = await Assert.That(await host.WaitAsync(() => !host.Recorder.Sites.IsEmpty, ct)).IsTrue();
        await NotifyAsync(
            new CacheNotification(
                Guid.NewGuid(),
                "a",
                AssetId.New().ToString(),
                "img/marker.png",
                ChangeKind.Updated,
                "v1"
            ).ToJson(),
            ct
        );
        _ = await Assert.That(await host.WaitAsync(() => !host.Recorder.Assets.IsEmpty, ct)).IsTrue();
        _ = await Assert.That(host.Audit.Entries).IsEmpty();
    }

    [Test]
    public async Task SiteConfiguration_ChangedByAnotherInstance_IsReloadedBeforeTheHandlersRun(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var writer = new PostgreSqlSiteConfigurationProvider(postgres.Content);
        await writer.SaveAsync(new SiteConfiguration("Old", new Uri("https://example.org/"), []), ct);
        var reader = new PostgreSqlSiteConfigurationProvider(postgres.Content);
        await reader.LoadAsync(ct);
        await using var host = await Host.StartAsync(postgres.Content, ct, reader);
        await writer.SaveAsync(new SiteConfiguration("New", new Uri("https://example.org/"), []), ct);

        await NotifyAsync(new CacheNotification(Guid.NewGuid(), "s", "", "", ChangeKind.Updated, null).ToJson(), ct);

        _ = await Assert.That(await host.WaitAsync(() => !host.Recorder.Sites.IsEmpty, ct)).IsTrue();
        _ = await Assert.That(reader.Current.Title).IsEqualTo("New");
    }

    [Test]
    public async Task SiteConfiguration_ChangedBeforeTheListenerStarts_IsReplayedByTheStart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var writer = new PostgreSqlSiteConfigurationProvider(postgres.Content);
        await writer.SaveAsync(new SiteConfiguration("Old", new Uri("https://example.org/"), []), ct);
        var reader = new PostgreSqlSiteConfigurationProvider(postgres.Content);
        await reader.LoadAsync(ct);
        // No notification: nobody was listening. A second load at startup must not hide the change from the listener.
        await writer.SaveAsync(new SiteConfiguration("New", new Uri("https://example.org/"), []), ct);
        await reader.LoadAsync(ct);
        await writer.SaveAsync(new SiteConfiguration("Newer", new Uri("https://example.org/"), []), ct);

        await using var host = await Host.StartAsync(postgres.Content, ct, reader);

        _ = await Assert.That(reader.Current.Title).IsEqualTo("Newer");
        _ = await Assert.That(host.Recorder.Sites.Count).IsEqualTo(1);
    }

    [Test]
    public async Task SiteConfiguration_UnchangedSinceTheLoad_IsNotReplayedByTheStart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var reader = new PostgreSqlSiteConfigurationProvider(postgres.Content);
        await reader.SaveAsync(new SiteConfiguration("Same", new Uri("https://example.org/"), []), ct);
        await reader.LoadAsync(ct);

        await using var host = await Host.StartAsync(postgres.Content, ct, reader);

        _ = await Assert.That(host.Recorder.Sites).IsEmpty();
    }

    [Test]
    public async Task Start_CancelledAfterListen_ReturnsTheListenerConnection(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var startup = CancellationTokenSource.CreateLinkedTokenSource(ct);
        // One connection only: a leaked LISTEN connection would block the open below.
        var single = new NpgsqlConnectionStringBuilder(postgres.ContentConnectionString)
        {
            MaxPoolSize = 1,
            Timeout = 5,
        };
        await using var listening = NpgsqlDataSource.Create(single.ConnectionString);
        // Without pooling every read opens a new connection: the startup is cancelled by the first read after the load,
        // which the listener makes once it listens.
        var loaded = false;
        var reading = new NpgsqlDataSourceBuilder(
            new NpgsqlConnectionStringBuilder(postgres.ContentConnectionString) { Pooling = false }.ConnectionString
        );
        _ = reading.UsePhysicalConnectionInitializer(
            _ => { },
            async _ =>
            {
                if (loaded)
                {
                    await startup.CancelAsync();
                    startup.Token.ThrowIfCancellationRequested();
                }
            }
        );
        await using var read = reading.Build();
        var reader = new PostgreSqlSiteConfigurationProvider(read);
        await new PostgreSqlSiteConfigurationProvider(postgres.Content).SaveAsync(
            new SiteConfiguration("Site", new Uri("https://example.org/"), []),
            ct
        );
        await reader.LoadAsync(ct);
        loaded = true;

        _ = await Assert
            .That(async () => await Host.StartAsync(listening, startup.Token, reader))
            .Throws<OperationCanceledException>();

        await using var connection = await listening.OpenConnectionAsync(ct);
    }

    [Test]
    public async Task Change_IsAuditedOnlyOnTheInstanceThatMadeIt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var origin = await Host.StartAsync(postgres.Content, ct);
        await using var other = await Host.StartAsync(postgres.Content, ct);

        await origin.PublishAsync(Change("docs/audited.md"), ct);
        // The listener handles one notification after the other: once the second arrived, the first one is done.
        await origin.PublishAsync(Change("docs/marker.md"), ct);

        _ = await Assert
            .That(await other.WaitAsync(() => other.Recorder.Contents.Any(c => c.Path.Value == "docs/marker.md"), ct))
            .IsTrue();
        _ = await Assert.That(other.Audit.Entries).IsEmpty();
        _ = await Assert.That(origin.Audit.Entries.Count(e => e.Target == "docs/audited.md")).IsEqualTo(1);
    }

    private static ContentChanged Change(string path) =>
        new()
        {
            ContentId = ContentId.New(),
            Path = new ContentPath(path),
            Kind = ChangeKind.Updated,
            Version = new ContentVersion("v1"),
        };

    private async Task NotifyAsync(string payload, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var command = postgres.Content.CreateCommand("SELECT pg_notify($1, $2)");
        _ = command.Parameters.Add(new NpgsqlParameter { Value = CacheNotification.Channel });
        _ = command.Parameters.Add(new NpgsqlParameter { Value = payload });
        _ = await command.ExecuteNonQueryAsync(ct);
    }

    private sealed class Host : IAsyncDisposable
    {
        private readonly IHostedService _listener;

        private Host(ServiceProvider provider, Recorder recorder, IHostedService listener)
        {
            Provider = provider;
            Recorder = recorder;
            _listener = listener;
        }

        public ServiceProvider Provider { get; }

        public Recorder Recorder { get; }

        public AuditSink Audit => (AuditSink)Provider.GetRequiredService<IAuditStore>();

        public async Task PublishAsync(ContentChanged message, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            await using var scope = Provider.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IMediator>().PublishAsync(message, ct);
        }

        public static async Task<Host> StartAsync(
            NpgsqlDataSource dataSource,
            CancellationToken ct,
            ISiteConfigurationProvider? configuration = null
        )
        {
            ct.ThrowIfCancellationRequested();
            var recorder = new Recorder();
            var services = new ServiceCollection();
            _ = services
                .AddLogging(b => b.SetMinimumLevel(LogLevel.Warning))
                .AddSingleton(dataSource)
                .AddSingleton<IAuditStore>(new AuditSink())
                .AddSingleton<IEventHandler<ContentChanged>>(recorder)
                .AddSingleton<IEventHandler<AssetChanged>>(recorder)
                .AddSingleton<IEventHandler<SiteConfigurationChanged>>(recorder)
                .AddForgePostgreSqlCacheInvalidation()
                .AddForgeCms();
            if (configuration is not null)
            {
                _ = services.AddSingleton(configuration);
            }

            var provider = services.BuildServiceProvider();
            var listener = provider.GetServices<IHostedService>().Single(s => s is PostgreSqlCacheListener);
            await listener.StartAsync(ct);
            return new Host(provider, recorder, listener);
        }

        public async Task<bool> WaitAsync(Func<bool> condition, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < deadline)
            {
                if (condition())
                {
                    return true;
                }

                await Task.Delay(50, ct);
            }

            return condition();
        }

        public async ValueTask DisposeAsync()
        {
            await _listener.StopAsync(CancellationToken.None);
            await Provider.DisposeAsync();
        }
    }

    private sealed class AuditSink : IAuditStore
    {
        public ConcurrentQueue<AuditEntry> Entries { get; } = new();

        public ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Entries.Enqueue(entry);
            return ValueTask.CompletedTask;
        }

        public ValueTask<AuditPage> ReadAsync(AuditQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class Recorder
        : IEventHandler<ContentChanged>,
            IEventHandler<AssetChanged>,
            IEventHandler<SiteConfigurationChanged>
    {
        public ConcurrentQueue<ContentChanged> Contents { get; } = new();

        public ConcurrentQueue<AssetChanged> Assets { get; } = new();

        public ConcurrentQueue<SiteConfigurationChanged> Sites { get; } = new();

        public Task HandleAsync(ContentChanged message, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Contents.Enqueue(message);
            return Task.CompletedTask;
        }

        public Task HandleAsync(AssetChanged message, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assets.Enqueue(message);
            return Task.CompletedTask;
        }

        public Task HandleAsync(SiteConfigurationChanged message, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Sites.Enqueue(message);
            return Task.CompletedTask;
        }
    }
}
