namespace NetEvolve.ForgeCMS.Search;

using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

/// <summary>Hands content and configuration changes to the <see cref="SearchIndexer"/>; it never blocks and never fails.</summary>
internal sealed class SearchIndexHandler(SearchIndexer indexer)
    : IEventHandler<ContentChanged>,
        IEventHandler<SiteConfigurationChanged>
{
    public Task HandleAsync(ContentChanged message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(message);
        indexer.ContentChanged(message.Path);
        return Task.CompletedTask;
    }

    public Task HandleAsync(SiteConfigurationChanged message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        indexer.ConfigurationChanged();
        return Task.CompletedTask;
    }
}
