namespace NetEvolve.ForgeCMS.Benchmarks.Search;

using System.Globalization;
using BenchmarkDotNet.Attributes;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Benchmarks.Store;

/// <summary>Building the in-memory index from bodies with many distinct words: what a stored position costs.</summary>
[MemoryDiagnoser]
[Config(typeof(ShortInProcessConfig))]
public class SearchIndexBuildBenchmarks
{
    private List<SearchDocument> _documents = null!;

    /// <summary>Builds the documents.</summary>
    [GlobalSetup]
    public void Setup() =>
        _documents = SearchContent.Documents(
            "doc",
            string.Join(' ', Enumerable.Range(0, 5000).Select(i => "w" + i.ToString(CultureInfo.InvariantCulture)))
        );

    /// <summary>One full rebuild.</summary>
    [Benchmark]
    public ISearchIndex ReplaceAll()
    {
        var index = SearchContent.NewIndex();
        index.ReplaceAllAsync(_documents, default).AsTask().GetAwaiter().GetResult();
        return index;
    }
}
