namespace NetEvolve.ForgeCMS.Diagnostics;

using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

/// <summary>Starts the link pass at startup and after content, asset and configuration changes (the watcher publishes them after every index rebuild).</summary>
internal sealed class DiagnosticsRefresh(ContentLinkChecker checker)
    : IEventHandler<ContentChanged>,
        IEventHandler<AssetChanged>,
        IEventHandler<SiteConfigurationChanged>,
        IHostedService
{
    public Task HandleAsync(ContentChanged message, CancellationToken cancellationToken) => RefreshAsync();

    public Task HandleAsync(AssetChanged message, CancellationToken cancellationToken) => RefreshAsync();

    public Task HandleAsync(SiteConfigurationChanged message, CancellationToken cancellationToken) => RefreshAsync();

    public Task StartAsync(CancellationToken cancellationToken) => RefreshAsync();

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private Task RefreshAsync()
    {
        checker.Request();
        return Task.CompletedTask;
    }
}
