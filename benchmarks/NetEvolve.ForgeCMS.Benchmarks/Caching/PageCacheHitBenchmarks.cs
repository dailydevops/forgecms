namespace NetEvolve.ForgeCMS.Benchmarks.Caching;

using System.Net;
using BenchmarkDotNet.Attributes;
using NetEvolve.ForgeCMS.Benchmarks.Support;

/// <summary>A page cache hit over HTTP for pages of growing size, answered with the body (200) and without it (304).</summary>
[MemoryDiagnoser]
public class PageCacheHitBenchmarks
{
    private static readonly Uri Post = new("/posts/post-00001", UriKind.Relative);

    private string _root = null!;
    private BenchmarkSite _site = null!;

    /// <summary>Gets or sets the approximate Markdown body size of the post.</summary>
    [Params(10 * 1024, 150 * 1024, 600 * 1024)]
    public int BodyBytes { get; set; }

    /// <summary>Writes the post, starts the site and warms the cache.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _root = BenchmarkContent.NewTempRoot();
        BenchmarkContent.Write(_root, posts: 1, bodyBytes: BodyBytes);
        _site = BenchmarkSite.Start(_root, pageCache: true);
        _ = _site.Get(Post.OriginalString);

        // Fails the setup when the page has a dynamic slot (filled per request) or a status is not the expected one.
        using var response = _site.Client.GetAsync(Post).GetAwaiter().GetResult();
        Require(response.Headers.CacheControl is { Public: true }, "The page is not publicly cacheable.");

        _ = Hit();
        _ = HitNotModified();
    }

    /// <summary>Stops the site and deletes the temporary content.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _site.Dispose();
        BenchmarkContent.Delete(_root);
    }

    /// <summary>Serves the cached page and discards the body.</summary>
    /// <returns>The status.</returns>
    [Benchmark]
    public HttpStatusCode Hit() => Send(ifNoneMatch: false, HttpStatusCode.OK);

    /// <summary>Answers a conditional request for the cached page.</summary>
    /// <returns>The status.</returns>
    [Benchmark]
    public HttpStatusCode HitNotModified() => Send(ifNoneMatch: true, HttpStatusCode.NotModified);

    // Constant messages, so a passing check allocates nothing inside the measured request.
    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private HttpStatusCode Send(bool ifNoneMatch, HttpStatusCode expected) =>
        SendAsync(ifNoneMatch, expected, CancellationToken.None).GetAwaiter().GetResult();

    private async Task<HttpStatusCode> SendAsync(bool ifNoneMatch, HttpStatusCode expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(HttpMethod.Get, Post);
        if (ifNoneMatch)
        {
            _ = request.Headers.TryAddWithoutValidation("If-None-Match", "*");
        }

        using var response = await _site
            .Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);
        Require(response.StatusCode == expected, "The page cache hit did not answer the expected status.");

        await response.Content.CopyToAsync(Stream.Null, ct).ConfigureAwait(false);
        return response.StatusCode;
    }
}
