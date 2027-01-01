namespace NetEvolve.ForgeCMS.Tests.Unit.Search;

using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Search;
using NetEvolve.ForgeCMS.Tests.Contracts.Search;

/// <summary>Runs the shared <see cref="ISearchIndex"/> contract against the index of the core.</summary>
[UnitTest]
[InheritsTests]
public sealed class InvertedSearchIndexTests : SearchIndexContractTests
{
    /// <inheritdoc/>
    protected override ISearchIndex Create() => new InvertedSearchIndex();

    [Test]
    [Arguments("doc", "zeta ", "")]
    [Arguments("doc", "", " zeta")]
    [Arguments("zeta", "", "")]
    public async Task Search_SnippetAllocationDoesNotGrowWithTheBody(string title, string first, string last)
    {
        var small = await AllocatedAsync(title, first, last, 100);
        var large = await AllocatedAsync(title, first, last, 20_000);

        _ = await Assert.That(large - small).IsLessThan(8_192);
    }

    private static async Task<long> AllocatedAsync(string title, string first, string last, int words)
    {
        var body = first + string.Concat(Enumerable.Repeat("lorem ipsum ", words)) + last;
        var index = new InvertedSearchIndex();
        await index.ReplaceAllAsync(
            [
                new SearchDocument
                {
                    Path = new ContentPath("a"),
                    Title = title,
                    Body = body,
                },
            ],
            default
        );
        _ = SearchQuery.TryCreate("zeta", 1, 10, out var query, out _);
        _ = await index.SearchAsync(query!, default);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var search = index.SearchAsync(query!, default);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        _ = await search;
        return allocated;
    }
}
