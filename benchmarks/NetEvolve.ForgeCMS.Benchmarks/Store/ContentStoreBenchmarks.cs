namespace NetEvolve.ForgeCMS.Benchmarks.Store;

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Benchmarks.Support;
using NetEvolve.ForgeCMS.FlatFile.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Content;

/// <summary>
/// Benchmarks the flat-file store with 100 and 1,000 generated items: a single read, a paged collection query, the tag
/// filter (the term page over HTTP, the only tag filter ForgeCMS has) and the cold build of the index.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(ShortInProcessConfig))]
public class ContentStoreBenchmarks
{
    private static readonly ContentPath Single = new("posts/post-00050.md");

    private string _root = null!;
    private BenchmarkSite _site = null!;
    private IContentStore _store = null!;
    private PathGuard _guard = null!;
    private SiteConfigurationLoader _configuration = null!;
    private ContentQuery _query = null!;

    /// <summary>Gets or sets the number of generated items.</summary>
    [Params(100, 1000)]
    public int ItemCount { get; set; }

    /// <summary>Generates the content, starts the site and prepares the cold-build parts.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _root = BenchmarkContent.NewTempRoot();
        BenchmarkContent.Write(_root, ItemCount, bodyBytes: 1024);
        _site = BenchmarkSite.Start(_root, pageCache: false);
        _store = _site.Services.GetRequiredService<IContentStore>();
        _guard = new PathGuard(_root);
        _configuration = new SiteConfigurationLoader(_root, NullLogger<SiteConfigurationLoader>.Instance);
        _configuration.Load();
        _query = new ContentQuery(
            "posts",
            PageSize: 10,
            Sort: new ContentSort(ContentSortField.Date, SortDirection.Descending),
            Page: 2
        );

        // Fails the setup when a case would measure nothing.
        // A post request builds the collection snapshot the cards of the term page are taken from.
        _ = _site.Get("/posts/post-00001");
        _ = _site.Get("/tags/bench/");
        if (ReadSingle() is null || QueryPage().TotalCount != ItemCount)
        {
            throw new InvalidOperationException("The generated content is not served as expected.");
        }
    }

    /// <summary>Stops the site and deletes the temporary content.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _site.Dispose();
        BenchmarkContent.Delete(_root);
    }

    /// <summary>Reads one item with its body.</summary>
    /// <returns>The item.</returns>
    [Benchmark]
    public ContentItem? ReadSingle() =>
        _store.GetAsync(Single, CancellationToken.None).AsTask().GetAwaiter().GetResult();

    /// <summary>Queries page 2 of the collection, newest first, 10 per page.</summary>
    /// <returns>The page.</returns>
    [Benchmark]
    public PagedResult<ContentItem> QueryPage() =>
        _store.QueryAsync(_query, CancellationToken.None).AsTask().GetAwaiter().GetResult();

    /// <summary>Requests the term page of the tag every item carries.</summary>
    /// <returns>The HTML.</returns>
    [Benchmark]
    public string TagFilter() => _site.Get("/tags/bench/");

    /// <summary>Builds the index of the content root from scratch (a new store scans all files).</summary>
    [Benchmark]
    public void IndexColdBuild()
    {
        using var store = new FlatFileContentStore(
            _guard,
            _configuration,
            Options.Create(new FlatFileOptions { ContentRoot = _root, WatchForChanges = false }),
            NullLogger<FlatFileContentStore>.Instance
        );
    }
}
