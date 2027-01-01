namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.PostgreSql.Notifications;
using NetEvolve.Pulse.Extensibility;
using Npgsql;

/// <summary>The cache notification payload, the notifier failure path and the registration; no database server needed.</summary>
public sealed class PostgreSqlCacheNotificationUnitTests
{
    // Nothing listens on port 1, so every command and connection attempt fails at once.
    private const string DeadConnection = "Host=127.0.0.1;Port=1;Timeout=1;Pooling=false";

    private static ServiceProvider Build(NpgsqlDataSource dataSource)
    {
        var services = new ServiceCollection();
        _ = services
            .AddLogging(b => b.SetMinimumLevel(LogLevel.None))
            .AddSingleton(dataSource)
            .AddForgePostgreSqlCacheInvalidation()
            .AddForgeCms();
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task ToJson_ThenTryParse_RoundTrips()
    {
        var notification = new CacheNotification(Guid.NewGuid(), "c", "id", "a/b", ChangeKind.Created, "v1");

        var parsed = CacheNotification.TryParse(notification.ToJson());

        _ = await Assert.That(parsed).IsEqualTo(notification);
    }

    [Test]
    public async Task TryParse_WithUnreadablePayload_ReturnsNull() =>
        _ = await Assert.That(CacheNotification.TryParse("not json")).IsNull();

    [Test]
    public async Task ToEvent_ForContent_ReturnsContentChanged()
    {
        var id = Guid.NewGuid();
        var notification = new CacheNotification(Guid.Empty, "c", id.ToString(), "blog/a.md", ChangeKind.Updated, "v2");

        var evt = notification.ToEvent("e1") as ContentChanged;

        _ = await Assert.That(evt).IsNotNull();
        _ = await Assert.That(evt!.Id).IsEqualTo("e1");
        _ = await Assert.That(evt.ContentId.ToString()).IsEqualTo(id.ToString());
        _ = await Assert.That(evt.Path.Value).IsEqualTo("blog/a.md");
        _ = await Assert.That(evt.Version!.Value.Value).IsEqualTo("v2");
        _ = await Assert.That(evt.IsReplayed).IsTrue();
    }

    [Test]
    public async Task ToEvent_ForContentWithoutVersion_HasNoVersion()
    {
        var notification = new CacheNotification(
            Guid.Empty,
            "c",
            Guid.NewGuid().ToString(),
            "blog/a.md",
            ChangeKind.Deleted,
            null
        );

        var evt = notification.ToEvent("e1") as ContentChanged;

        _ = await Assert.That(evt!.Version).IsNull();
    }

    [Test]
    public async Task ToEvent_ForAsset_ReturnsAssetChanged()
    {
        var notification = new CacheNotification(
            Guid.Empty,
            "a",
            Guid.NewGuid().ToString(),
            "img/a.png",
            ChangeKind.Updated,
            "v3"
        );

        var evt = notification.ToEvent("e2") as AssetChanged;

        _ = await Assert.That(evt).IsNotNull();
        _ = await Assert.That(evt!.Path.Value).IsEqualTo("img/a.png");
        _ = await Assert.That(evt.Version!.Value.Value).IsEqualTo("v3");
        _ = await Assert.That(evt.IsReplayed).IsTrue();
    }

    [Test]
    public async Task ToEvent_ForAssetWithoutVersion_HasNoVersion()
    {
        var notification = new CacheNotification(
            Guid.Empty,
            "a",
            Guid.NewGuid().ToString(),
            "img/a.png",
            ChangeKind.Deleted,
            null
        );

        var evt = notification.ToEvent("e2") as AssetChanged;

        _ = await Assert.That(evt!.Version).IsNull();
    }

    [Test]
    public async Task ToEvent_ForSiteConfigurationOrUnknownType_ReturnsNull()
    {
        _ = await Assert
            .That(new CacheNotification(Guid.Empty, "s", "", "", ChangeKind.Updated, null).ToEvent("e"))
            .IsNull();
        _ = await Assert
            .That(new CacheNotification(Guid.Empty, "x", "", "", ChangeKind.Updated, null).ToEvent("e"))
            .IsNull();
    }

    [Test]
    public async Task ToEvent_WithInvalidIdentifier_ReturnsNull()
    {
        _ = await Assert
            .That(new CacheNotification(Guid.Empty, "c", "no-guid", "a.md", ChangeKind.Updated, null).ToEvent("e"))
            .IsNull();
        _ = await Assert
            .That(new CacheNotification(Guid.Empty, "a", "no-guid", "a.png", ChangeKind.Updated, null).ToEvent("e"))
            .IsNull();
    }

    [Test]
    public async Task Notifier_WhenTheDatabaseIsUnreachable_LogsAndDoesNotThrow(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var dataSource = NpgsqlDataSource.Create(DeadConnection);
        await using var provider = Build(dataSource);
        var notifier = provider.GetRequiredService<PostgreSqlCacheNotifier>();

        await notifier.HandleAsync(
            new ContentChanged
            {
                ContentId = ContentId.New(),
                Path = new ContentPath("a.md"),
                Kind = ChangeKind.Updated,
                Version = new ContentVersion("v1"),
            },
            ct
        );
        await notifier.HandleAsync(
            new AssetChanged
            {
                AssetId = AssetId.New(),
                Path = new AssetPath("a.png"),
                Kind = ChangeKind.Updated,
                Version = new AssetVersion("v1"),
            },
            ct
        );
        await notifier.HandleAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, ct);
    }

    [Test]
    public async Task Notifier_WithACancelledToken_Throws()
    {
        await using var dataSource = NpgsqlDataSource.Create(DeadConnection);
        await using var provider = Build(dataSource);
        var notifier = provider.GetRequiredService<PostgreSqlCacheNotifier>();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () =>
                await notifier.HandleAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, cts.Token)
            )
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task Notifier_ForAnEventReplayedFromAnotherInstance_SendsNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var dataSource = NpgsqlDataSource.Create(DeadConnection);
        await using var provider = Build(dataSource);
        var notifier = provider.GetRequiredService<PostgreSqlCacheNotifier>();
        var remote = provider.GetRequiredService<RemoteEvents>();
        var id = remote.Add();

        // An unreachable server would only be logged; the replayed id must not even try, so it stays marked as remote.
        await notifier.HandleAsync(new SiteConfigurationChanged { Id = id, Kind = ChangeKind.Updated }, ct);

        _ = await Assert.That(remote.Contains(id)).IsTrue();
        remote.Remove(id);
        _ = await Assert.That(remote.Contains(id)).IsFalse();
    }

    [Test]
    public async Task Listener_WhenTheDatabaseIsUnreachable_StartsAndStopsCleanly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var dataSource = NpgsqlDataSource.Create(DeadConnection);
        await using var provider = Build(dataSource);
        var listener = provider.GetServices<IHostedService>().Single(s => s is PostgreSqlCacheListener);

        await listener.StartAsync(ct);
        await Task.Delay(TimeSpan.FromMilliseconds(600), ct);
        await listener.StopAsync(ct);
    }

    [Test]
    public async Task AddForgePostgreSqlCacheInvalidation_CalledTwice_RegistersOnce()
    {
        var services = new ServiceCollection();

        _ = services.AddForgePostgreSqlCacheInvalidation().AddForgePostgreSqlCacheInvalidation();

        _ = await Assert.That(services.Count(d => d.ServiceType == typeof(InstanceId))).IsEqualTo(1);
        _ = await Assert.That(services.Count(d => d.ServiceType == typeof(IHostedService))).IsEqualTo(1);
        _ = await Assert.That(services.Count(d => d.ServiceType == typeof(IEventHandler<ContentChanged>))).IsEqualTo(1);
    }

    [Test]
    public async Task AddForgePostgreSqlCacheInvalidation_WithoutServices_Throws() =>
        _ = await Assert
            .That(() => PostgreSqlCacheNotificationExtensions.AddForgePostgreSqlCacheInvalidation(null!))
            .Throws<ArgumentNullException>();
}
