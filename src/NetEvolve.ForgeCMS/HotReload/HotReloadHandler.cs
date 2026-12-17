namespace NetEvolve.ForgeCMS.HotReload;

using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

/// <summary>Turns every change event into a reload broadcast. It never throws into the publisher.</summary>
internal sealed class HotReloadHandler(HotReloadHub hub)
    : IEventHandler<ContentChanged>,
        IEventHandler<AssetChanged>,
        IEventHandler<SiteConfigurationChanged>
{
    public Task HandleAsync(ContentChanged message, CancellationToken cancellationToken) => BroadcastAsync();

    public Task HandleAsync(AssetChanged message, CancellationToken cancellationToken) => BroadcastAsync();

    public Task HandleAsync(SiteConfigurationChanged message, CancellationToken cancellationToken) => BroadcastAsync();

    private Task BroadcastAsync()
    {
        hub.Broadcast();
        return Task.CompletedTask;
    }
}
