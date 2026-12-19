namespace NetEvolve.ForgeCMS.ReadingAids;

using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

/// <summary>Drops the collection snapshots when content or the configuration changes; it never blocks and never fails.</summary>
internal sealed class ReadingAidsHandler(ReadingAidsCache cache)
    : IEventHandler<ContentChanged>,
        IEventHandler<SiteConfigurationChanged>
{
    public Task HandleAsync(ContentChanged message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(message);
        cache.Clear();
        return Task.CompletedTask;
    }

    public Task HandleAsync(SiteConfigurationChanged message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(message);
        cache.Clear();
        return Task.CompletedTask;
    }
}
