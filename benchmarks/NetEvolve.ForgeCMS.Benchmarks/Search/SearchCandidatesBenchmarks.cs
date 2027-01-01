namespace NetEvolve.ForgeCMS.Benchmarks.Search;

using System.Globalization;
using BenchmarkDotNet.Attributes;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Benchmarks.Store;

/// <summary>A broad query on the in-memory index: 10,000 short documents match, one page is returned.</summary>
[MemoryDiagnoser]
[Config(typeof(ShortInProcessConfig))]
public class SearchCandidatesBenchmarks
{
    private ISearchIndex _index = null!;
    private SearchQuery _query = null!;

    /// <summary>The query text.</summary>
    [Params("alpha", "alpha beta gamma")]
    public string Query { get; set; } = "";

    /// <summary>Fills the index.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _index = SearchContent.NewIndex();
        var documents = Enumerable
            .Range(0, SearchLimits.MaxCandidates)
            .Select(i => new SearchDocument
            {
                Path = new ContentPath(string.Create(CultureInfo.InvariantCulture, $"posts/s{i:D5}.md")),
                Title = "doc",
                Body = "alpha beta gamma delta",
            })
            .ToList();
        _index.ReplaceAllAsync(documents, default).AsTask().GetAwaiter().GetResult();
        _ = SearchQuery.TryCreate(Query, 1, 10, out var query, out _);
        _query = query!;
        if (Page().TotalCount != SearchLimits.MaxCandidates)
        {
            throw new InvalidOperationException("Unexpected search result.");
        }
    }

    /// <summary>One search.</summary>
    [Benchmark]
    public SearchResult Page() => _index.SearchAsync(_query, default).AsTask().GetAwaiter().GetResult();
}
