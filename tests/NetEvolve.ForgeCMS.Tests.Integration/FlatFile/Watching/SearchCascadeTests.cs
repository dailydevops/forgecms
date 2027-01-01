namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Search;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;
using NetEvolve.ForgeCMS.Theming;

public class SearchCascadeTests
{
    private const string Section = "docs/sec/_index.md";

    [Test]
    public async Task CascadeDraft_AddedAndRemoved_IsFollowedBySearch(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness(
            // The indexer needs the templates of a theme, as in a real host.
            configure: s =>
            s.AddForgeCms().AddForgeCmsTheme<TestTheme>()
        );
        h.Fixture.Write(Section, "---\ntitle: Sec\n---\n");
        h.Fixture.Write("docs/sec/a.md", "---\ntitle: A\n---\nneedle\n");
        _ = await h.StartAsync(ct);
        var indexer = h.Services.GetServices<IHostedService>().OfType<SearchIndexer>().Single();
        await indexer.StartAsync(ct);
        try
        {
            await CountIsAsync(h, 1, ct);

            h.Write(Section, "---\ntitle: Sec\ncascade:\n  draft: true\n---\n");
            await CountIsAsync(h, 0, ct);

            h.Write(Section, "---\ntitle: Sec\n---\n");
            await CountIsAsync(h, 1, ct);
        }
        finally
        {
            await indexer.StopAsync(CancellationToken.None);
        }

        _ = await Assert.That(h.Errors).IsEmpty();
    }

    private static async Task CountIsAsync(WatcherHarness h, int expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var index = h.Services.GetRequiredService<ISearchIndex>();
        _ = SearchQuery.TryCreate("needle", 1, SearchLimits.MaxPageSize, out var query, out _);
        var deadline = DateTime.UtcNow + WatcherHarness.Timeout;
        SearchResult result;
        do
        {
            await Task.Delay(20, ct);
            result = await index.SearchAsync(query!, ct);
        } while (
            (result.State != SearchIndexState.Ready || result.TotalCount != expected) && DateTime.UtcNow < deadline
        );

        _ = await Assert.That(result.TotalCount).IsEqualTo(expected);
    }
}
