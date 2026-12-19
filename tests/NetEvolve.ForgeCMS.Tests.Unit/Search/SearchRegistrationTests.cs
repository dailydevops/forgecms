namespace NetEvolve.ForgeCMS.Tests.Unit.Search;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Search;
using NetEvolve.Pulse.Extensibility;

public sealed class SearchRegistrationTests
{
    private sealed class OwnIndex : ISearchIndex
    {
        public ValueTask<SearchResult> SearchAsync(SearchQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public ValueTask UpsertAsync(SearchDocument document, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public ValueTask RemoveAsync(
            NetEvolve.ForgeCMS.Abstractions.Content.ContentPath path,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public ValueTask ReplaceAllAsync(
            IReadOnlyList<SearchDocument> documents,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();
    }

    [Test]
    public async Task AddForgeCms_RegistersTheCoreIndex_TheIndexerAndTheHandlers()
    {
        var services = new ServiceCollection();
        _ = services.AddLogging().AddForgeCms();

        await using var provider = services.BuildServiceProvider();

        _ = await Assert.That(provider.GetRequiredService<ISearchIndex>()).IsTypeOf<InvertedSearchIndex>();
        _ = await Assert.That(provider.GetServices<IHostedService>().OfType<SearchIndexer>().Count()).IsEqualTo(1);
        _ = await Assert
            .That(provider.GetServices<IEventHandler<ContentChanged>>().OfType<SearchIndexHandler>().Count())
            .IsEqualTo(1);
        _ = await Assert
            .That(provider.GetServices<IEventHandler<SiteConfigurationChanged>>().OfType<SearchIndexHandler>().Count())
            .IsEqualTo(1);
    }

    [Test]
    public async Task AHostIndex_IsNotReplacedByTheCoreIndex()
    {
        var services = new ServiceCollection();
        _ = services.AddLogging().AddSingleton<ISearchIndex>(new OwnIndex()).AddForgeCms();

        await using var provider = services.BuildServiceProvider();

        _ = await Assert.That(provider.GetRequiredService<ISearchIndex>()).IsTypeOf<OwnIndex>();
    }
}
