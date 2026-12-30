namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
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
                "SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity WHERE query LIKE 'LISTEN%' AND pid <> pg_backend_pid()"
            )
        )
        {
            _ = await kill.ExecuteScalarAsync(ct);
        }

        _ = await Assert.That(await host.WaitAsync(() => !host.Recorder.Sites.IsEmpty, ct)).IsTrue();
    }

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

        public static async Task<Host> StartAsync(NpgsqlDataSource dataSource, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var recorder = new Recorder();
            var services = new ServiceCollection();
            _ = services
                .AddLogging(b => b.SetMinimumLevel(LogLevel.Warning))
                .AddSingleton(dataSource)
                .AddSingleton<IEventHandler<ContentChanged>>(recorder)
                .AddSingleton<IEventHandler<AssetChanged>>(recorder)
                .AddSingleton<IEventHandler<SiteConfigurationChanged>>(recorder)
                .AddForgePostgreSqlCacheInvalidation()
                .AddForgeCms();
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
