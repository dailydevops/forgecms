namespace NetEvolve.ForgeCMS.Benchmarks.Rendering;

using BenchmarkDotNet.Attributes;
using NetEvolve.ForgeCMS.Benchmarks.Support;

/// <summary>
/// Benchmarks the public rendering path (in-process site, flat-file store, default theme, requested over HTTP): a post
/// with a 10 KB body and the list page, each as cache miss (page cache off) and cache hit (page cache warm), and a post in a site of 150 posts that share one tag.
/// </summary>
[MemoryDiagnoser]
public class PageRenderingBenchmarks
{
    private const string Post = "/posts/post-00001";
    private const string List = "/posts/";

    private string _root = null!;
    private string _sharedRoot = null!;
    private BenchmarkSite _shared = null!;
    private BenchmarkSite _miss = null!;
    private BenchmarkSite _hit = null!;

    /// <summary>Writes 25 posts of 10 KB, starts both sites and warms the cache of the second one.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _root = BenchmarkContent.NewTempRoot();
        BenchmarkContent.Write(_root, posts: 25, bodyBytes: 10 * 1024);
        _miss = BenchmarkSite.Start(_root, pageCache: false);
        _hit = BenchmarkSite.Start(_root, pageCache: true);

        // 150 posts that all carry the tag bench: more than the 100 newest items per tag the related posts look at.
        _sharedRoot = BenchmarkContent.NewTempRoot();
        BenchmarkContent.Write(_sharedRoot, posts: 150, bodyBytes: 10 * 1024);
        _shared = BenchmarkSite.Start(_sharedRoot, pageCache: false);

        // Fails the setup when an address does not answer 200, so no benchmark measures an error page.
        _ = _miss.Get(Post);
        _ = _miss.Get(List);
        _ = _hit.Get(Post);
        _ = _hit.Get(List);
        _ = _shared.Get(Post);
    }

    /// <summary>Stops the sites and deletes the temporary content.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _miss.Dispose();
        _hit.Dispose();
        _shared.Dispose();
        BenchmarkContent.Delete(_root);
        BenchmarkContent.Delete(_sharedRoot);
    }

    /// <summary>Renders the post on every request.</summary>
    /// <returns>The HTML.</returns>
    [Benchmark(Baseline = true)]
    public string PostCacheMiss() => _miss.Get(Post);

    /// <summary>Renders a post on every request in a site of 150 posts that share one tag.</summary>
    /// <returns>The HTML.</returns>
    [Benchmark]
    public string PostSharedTagCacheMiss() => _shared.Get(Post);

    /// <summary>Serves the post from the page cache.</summary>
    /// <returns>The HTML.</returns>
    [Benchmark]
    public string PostCacheHit() => _hit.Get(Post);

    /// <summary>Renders the list page on every request.</summary>
    /// <returns>The HTML.</returns>
    [Benchmark]
    public string ListCacheMiss() => _miss.Get(List);

    /// <summary>Serves the list page from the page cache.</summary>
    /// <returns>The HTML.</returns>
    [Benchmark]
    public string ListCacheHit() => _hit.Get(List);
}
