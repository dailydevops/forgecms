namespace NetEvolve.ForgeCMS.PostgreSql.Notifications;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;
using Npgsql;

/// <summary>
/// Tells the other instances about a change with <c>pg_notify</c>. The event is published after the write has succeeded, so
/// the notification follows the commit. A failed notification is logged and never fails the command. Events replayed from
/// another instance are not sent again.
/// </summary>
internal sealed partial class PostgreSqlCacheNotifier(
    NpgsqlDataSource dataSource,
    InstanceId instance,
    RemoteEvents remote,
    ILogger<PostgreSqlCacheNotifier> logger
) : IEventHandler<ContentChanged>, IEventHandler<AssetChanged>, IEventHandler<SiteConfigurationChanged>
{
    public Task HandleAsync(ContentChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();
        return NotifyAsync(
            message.Id,
            new(
                instance.Value,
                "c",
                message.ContentId.ToString(),
                message.Path.Value,
                message.Kind,
                message.Version?.Value
            ),
            cancellationToken
        );
    }

    public Task HandleAsync(AssetChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();
        return NotifyAsync(
            message.Id,
            new(
                instance.Value,
                "a",
                message.AssetId.ToString(),
                message.Path.Value,
                message.Kind,
                message.Version?.Value
            ),
            cancellationToken
        );
    }

    public Task HandleAsync(SiteConfigurationChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();
        return NotifyAsync(
            message.Id,
            new(instance.Value, "s", string.Empty, string.Empty, message.Kind, null),
            cancellationToken
        );
    }

    private async Task NotifyAsync(string eventId, CacheNotification notification, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (remote.Contains(eventId))
        {
            return;
        }

        try
        {
            var command = dataSource.CreateCommand("SELECT pg_notify($1, $2)");
            await using var disposer = command.ConfigureAwait(false);
            _ = command.Parameters.Add(new NpgsqlParameter { Value = CacheNotification.Channel });
            _ = command.Parameters.Add(new NpgsqlParameter { Value = notification.ToJson() });
            _ = await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogNotifyFailure(logger, ex);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "The other instances could not be notified about a change; their caches expire on their own."
    )]
    private static partial void LogNotifyFailure(ILogger logger, Exception exception);
}
