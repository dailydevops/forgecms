namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.PostgreSql.Notifications;
using NetEvolve.Pulse.Extensibility;
using Npgsql;

/// <summary>A change published by one instance reaches the event handlers of the other instances through LISTEN/NOTIFY.</summary>
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlCacheNotificationTests(PostgreSqlFixture postgres)
{
    private static ContentChanged Change(string path) =>
        new()
        {
            ContentId = ContentId.New(),
            Path = new ContentPath(path),
            Kind = ChangeKind.Updated,
        };

    [Test]
    public async Task Publish_OnOneInstance_ReachesTheOtherInstanceOnceAndDoesNotEcho(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var a = await Instance.StartAsync(postgres.Content, ct);
        await using var b = await Instance.StartAsync(postgres.Content, ct);
        var change = Change("blog/two-instances.md");

        await a.PublishAsync(change, ct);

        var seen = await b.WaitForAsync(change.Path.Value, TimeSpan.FromSeconds(10), ct);
        _ = await Assert.That(seen).IsNotNull();
        _ = await Assert.That(seen!.ContentId).IsEqualTo(change.ContentId);
        _ = await Assert.That(seen.Kind).IsEqualTo(ChangeKind.Updated);
        await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
        _ = await Assert.That(a.Count(change.Path.Value)).IsEqualTo(1);
        _ = await Assert.That(b.Count(change.Path.Value)).IsEqualTo(1);
    }

    [Test]
    public async Task Publish_AfterTheListenerConnectionIsLost_ReachesTheOtherInstanceAfterReconnect(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var a = await Instance.StartAsync(postgres.Content, ct);
        await using var b = await Instance.StartAsync(postgres.Content, ct);
        await using (
            var kill = postgres.Content.CreateCommand(
                "SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity WHERE datname = current_database() AND query LIKE 'LISTEN%' AND pid <> pg_backend_pid()"
            )
        )
        {
            _ = await kill.ExecuteScalarAsync(ct);
        }

        var change = Change("blog/after-reconnect.md");
        ContentChanged? seen = null;
        for (var attempt = 0; attempt < 40 && seen is null; attempt++)
        {
            await a.PublishAsync(change with { Id = Guid.NewGuid().ToString("N") }, ct);
            seen = await b.WaitForAsync(change.Path.Value, TimeSpan.FromMilliseconds(500), ct);
        }

        _ = await Assert.That(seen).IsNotNull();
    }

    private sealed class Instance : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly Recorder _recorder;
        private readonly IHostedService _listener;

        private Instance(ServiceProvider provider, Recorder recorder, IHostedService listener)
        {
            _provider = provider;
            _recorder = recorder;
            _listener = listener;
        }

        public static async Task<Instance> StartAsync(NpgsqlDataSource dataSource, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var recorder = new Recorder();
            var services = new ServiceCollection();
            _ = services
                .AddLogging(b => b.SetMinimumLevel(LogLevel.Warning))
                .AddSingleton(dataSource)
                .AddSingleton<IEventHandler<ContentChanged>>(recorder)
                .AddForgePostgreSqlCacheInvalidation()
                .AddForgeCms();
            var provider = services.BuildServiceProvider();
            var listener = provider
                .GetServices<IHostedService>()
                .Single(s => s.GetType().Name.Contains("Cache", StringComparison.Ordinal));
            await listener.StartAsync(ct);
            return new Instance(provider, recorder, listener);
        }

        public async Task PublishAsync(ContentChanged change, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            using var scope = _provider.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IMediator>().PublishAsync(change, ct);
        }

        public int Count(string path) => _recorder.Seen.Count(c => c.Path.Value == path);

        public async Task<ContentChanged?> WaitForAsync(string path, TimeSpan timeout, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(timeout);
            try
            {
                while (true)
                {
                    var hit = _recorder.Seen.FirstOrDefault(c => c.Path.Value == path);
                    if (hit is not null)
                    {
                        return hit;
                    }

                    await Task.Delay(50, limit.Token);
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return null;
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _listener.StopAsync(CancellationToken.None);
            await _provider.DisposeAsync();
        }
    }

    private sealed class Recorder : IEventHandler<ContentChanged>
    {
        public ConcurrentQueue<ContentChanged> Seen { get; } = new();

        public Task HandleAsync(ContentChanged message, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Seen.Enqueue(message);
            return Task.CompletedTask;
        }
    }
}
