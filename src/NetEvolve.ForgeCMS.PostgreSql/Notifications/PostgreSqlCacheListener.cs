namespace NetEvolve.ForgeCMS.PostgreSql.Notifications;

using System.Collections.Concurrent;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.PostgreSql.Configuration;
using NetEvolve.ForgeCMS.PostgreSql.Routing;
using NetEvolve.Pulse.Extensibility;
using Npgsql;

/// <summary>
/// Listens for the notifications of the other instances and replays each as the local event, so the handlers that clear the
/// local <c>HybridCache</c> run as for a local change. A lost connection is re-established with a growing delay; because
/// notifications sent meanwhile are lost, a reconnect clears the whole site cache. The first connection is made in
/// <see cref="StartAsync"/>, so a change after startup is never missed, and a site configuration changed since it was
/// loaded is replayed there; if it fails the loop keeps trying.
/// </summary>
internal sealed partial class PostgreSqlCacheListener(
    NpgsqlDataSource dataSource,
    IMediator mediator,
    InstanceId instance,
    RemoteEvents remote,
    ILogger<PostgreSqlCacheListener> logger,
    PostgreSqlRouteRefresh? routes = null,
    ISiteConfigurationProvider? configuration = null
) : IHostedService, IDisposable
{
    internal static readonly TimeSpan MinDelay = TimeSpan.FromMilliseconds(250);
    internal static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(30);

    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentQueue<string> _received = new();
    private Task _loop = Task.CompletedTask;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        NpgsqlConnection? first = null;
        try
        {
            first = await ListenAsync(cancellationToken).ConfigureAwait(false);

            // A change committed between the load and LISTEN sent its notification to nobody.
            if (
                configuration is PostgreSqlSiteConfigurationProvider provider
                && await provider.HasChangedSinceFirstReadAsync(cancellationToken).ConfigureAwait(false)
            )
            {
                // An empty payload is unreadable: the configuration is reloaded and everything is cleared.
                await HandleAsync(string.Empty, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            // The reconnect replays everything, so nothing is missed.
            if (first is not null)
            {
                await first.DisposeAsync().ConfigureAwait(false);
                first = null;
            }

            if (ex is OperationCanceledException)
            {
                throw;
            }

            LogConnectionLost(logger, ex);
        }

        // Not Task.Run: a stop right after the start would cancel before the loop took over the connection.
        _loop = RunAsync(first, _stopping.Token);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _stopping.CancelAsync().ConfigureAwait(false);
        await _loop.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Dispose() => _stopping.Dispose();

    private async Task<NpgsqlConnection> ListenAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var connection = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        try
        {
            connection.Notification += (_, e) => _received.Enqueue(e.Payload);
            var command = new NpgsqlCommand($"LISTEN {CacheNotification.Channel}", connection);
            await using var disposer = command.ConfigureAwait(false);
            _ = await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task RunAsync(NpgsqlConnection? connection, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var delay = MinDelay;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (connection is null)
                {
                    connection = await ListenAsync(ct).ConfigureAwait(false);
                    // Notifications sent while the connection was down are lost.
                    await ReplayAsync(
                            new CacheNotification(
                                Guid.Empty,
                                "s",
                                string.Empty,
                                string.Empty,
                                ChangeKind.Updated,
                                null
                            ),
                            ct
                        )
                        .ConfigureAwait(false);
                    LogReconnected(logger);
                }

                delay = MinDelay;
                while (true)
                {
                    await connection.WaitAsync(ct).ConfigureAwait(false);
                    while (_received.TryDequeue(out var payload))
                    {
                        await HandleAsync(payload, ct).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                LogConnectionLost(logger, ex);
            }

            if (connection is not null)
            {
                await connection.DisposeAsync().ConfigureAwait(false);
                connection = null;
            }

            _received.Clear();
            try
            {
                await Task.Delay(delay, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, MaxDelay.Ticks));
        }

        if (connection is not null)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task HandleAsync(string payload, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var notification = CacheNotification.TryParse(payload);
        if (notification?.Origin == instance.Value)
        {
            return;
        }

        // Unreadable or unknown: clear everything.
        await ReplayAsync(
                notification
                    ?? new CacheNotification(Guid.Empty, "s", string.Empty, string.Empty, ChangeKind.Updated, null),
                ct
            )
            .ConfigureAwait(false);
    }

    private async Task ReplayAsync(CacheNotification notification, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var id = remote.Add();
        try
        {
            var change = notification.ToEvent(id);
            // No event means the site configuration (or anything, after a reconnect). The row is read before the route
            // index, which is built from it. A database failure drops the connection, and the reconnect tries again.
            if (change is null && configuration is PostgreSqlSiteConfigurationProvider provider)
            {
                _ = await provider.ReloadAsync(ct).ConfigureAwait(false);
            }

            // The events promise that the route index reflects the change, and the handlers that clear the cache run
            // beside each other: the index is refreshed before any of them, whatever the change is.
            if (routes is not null)
            {
                await routes.RefreshAsync(ct).ConfigureAwait(false);
            }

            switch (change)
            {
                case ContentChanged content:
                    await mediator.PublishAsync(content, ct).ConfigureAwait(false);
                    break;
                case AssetChanged asset:
                    await mediator.PublishAsync(asset, ct).ConfigureAwait(false);
                    break;
                default:
                    await mediator
                        .PublishAsync(
                            new SiteConfigurationChanged
                            {
                                Id = id,
                                Kind = ChangeKind.Updated,
                                IsReplayed = true,
                            },
                            ct
                        )
                        .ConfigureAwait(false);
                    break;
            }
        }
        finally
        {
            remote.Remove(id);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The cache notification connection is not available; retrying.")]
    private static partial void LogConnectionLost(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "The cache notification connection is back; the cache was cleared."
    )]
    private static partial void LogReconnected(ILogger logger);
}
