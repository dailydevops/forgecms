namespace NetEvolve.ForgeCMS.Benchmarks.Search;

using BenchmarkDotNet.Attributes;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Benchmarks.Store;

/// <summary>One result page of the in-memory index: 50 documents match.</summary>
[MemoryDiagnoser]
[Config(typeof(ShortInProcessConfig))]
public class SearchSnippetBenchmarks
{
    private ISearchIndex _index = null!;
    private SearchQuery _query = null!;

    /// <summary>Characters of each body.</summary>
    [Params(1024, 32 * 1024, 256 * 1024)]
    public int BodyChars { get; set; }

    /// <summary>Hits per page.</summary>
    [Params(10, 50)]
    public int PageSize { get; set; }

    /// <summary>Where the searched word is.</summary>
    [Params(MatchPosition.Early, MatchPosition.Late, MatchPosition.TitleOnly)]
    public MatchPosition Match { get; set; }

    /// <summary>Fills the index.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _index = SearchContent.NewIndex();
        var title = Match == MatchPosition.TitleOnly ? "needle" : "doc";
        _index
            .ReplaceAllAsync(SearchContent.Documents(title, SearchContent.Body(BodyChars, Match)), default)
            .AsTask()
            .GetAwaiter()
            .GetResult();
        _ = SearchQuery.TryCreate("needle", 1, PageSize, out var query, out _);
        _query = query!;
        var result = Page();
        var snippets = Match != MatchPosition.TitleOnly;
        if (result.Hits.Count != PageSize || result.Hits.Any(h => (h.Snippet.Count > 0) != snippets))
        {
            throw new InvalidOperationException("Unexpected search result.");
        }
    }

    /// <summary>One search with snippets.</summary>
    [Benchmark]
    public SearchResult Page() => _index.SearchAsync(_query, default).AsTask().GetAwaiter().GetResult();
}
