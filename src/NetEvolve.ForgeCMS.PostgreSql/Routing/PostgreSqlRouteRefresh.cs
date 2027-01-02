namespace NetEvolve.ForgeCMS.PostgreSql.Routing;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.PostgreSql.Configuration;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// Builds the route table of PostgreSQL when the host starts and again when the configuration or an asset changes.
/// Content changes are covered by the commands, which refresh the index themselves. Does nothing when the registered
/// route index is another one.
/// </summary>
internal sealed partial class PostgreSqlRouteRefresh(IServiceProvider services, ILogger<PostgreSqlRouteRefresh> logger)
    : IHostedLifecycleService,
        IEventHandler<AssetChanged>,
        IEventHandler<SiteConfigurationChanged>
{
    // StartingAsync runs before every StartAsync, so no hosted service reads an empty table. The configuration row is
    // loaded here as well, because its own loader may be registered after this one.
    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Index is not { } index)
        {
            return;
        }

        if (services.GetService(typeof(ISiteConfigurationProvider)) is PostgreSqlSiteConfigurationProvider provider)
        {
            await provider.LoadAsync(cancellationToken).ConfigureAwait(false);
        }

        await index.RefreshAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task HandleAsync(AssetChanged message, CancellationToken cancellationToken) =>
        RefreshAsync(cancellationToken);

    public Task HandleAsync(SiteConfigurationChanged message, CancellationToken cancellationToken) =>
        RefreshAsync(cancellationToken);

    // A failure keeps the old table; it must not fail the change that was already made.
    internal async Task RefreshAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            if (Index is { } index)
            {
                await index.RefreshAsync(ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogRefreshFailed(logger, ex);
        }
    }

    private ContentRouteTable? Index => services.GetService(typeof(IContentRouteIndex)) as ContentRouteTable;

    [LoggerMessage(Level = LogLevel.Error, Message = "Refreshing the route index failed; the old state is kept.")]
    private static partial void LogRefreshFailed(ILogger logger, Exception exception);
}
