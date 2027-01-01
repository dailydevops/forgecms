namespace NetEvolve.ForgeCMS.Benchmarks.Assets;

using System.Net;
using System.Net.Http.Headers;
using BenchmarkDotNet.Attributes;
using NetEvolve.ForgeCMS.Benchmarks.Store;
using NetEvolve.ForgeCMS.Benchmarks.Support;

/// <summary>
/// Benchmarks asset delivery from the flat-file store over HTTP on a test server: a conditional request (304),
/// HEAD, the range 0-99 and, as the regression check, the full GET.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(ShortInProcessConfig))]
public class AssetDeliveryBenchmarks
{
    private const string Address = "/media/asset.png";

    private string _root = null!;
    private BenchmarkSite _site = null!;
    private EntityTagHeaderValue _etag = null!;

    /// <summary>Gets or sets the size of the asset in bytes (100 KiB, 10 MiB, 100 MiB).</summary>
    [Params(100 * 1024, 10 * 1024 * 1024, 100 * 1024 * 1024)]
    public int Size { get; set; }

    /// <summary>Writes the asset, dated an hour back like any file that is not being written, and starts the site.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _root = BenchmarkContent.NewTempRoot();
        BenchmarkContent.Write(_root, posts: 1, bodyBytes: 100);
        var file = Path.Combine(_root, "media", "asset.png");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, new byte[Size]);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-1));
        _site = BenchmarkSite.Start(_root, pageCache: false);

        using var first = Send(HttpMethod.Get, HttpStatusCode.OK, _ => { });
        _etag = first.Headers.ETag!;
    }

    /// <summary>Stops the site and removes the content.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _site.Dispose();
        BenchmarkContent.Delete(_root);
    }

    /// <summary>A conditional request for the unchanged file.</summary>
    /// <returns>The status code.</returns>
    [Benchmark]
    public HttpStatusCode NotModified()
    {
        using var response = Send(HttpMethod.Get, HttpStatusCode.NotModified, r => r.Headers.IfNoneMatch.Add(_etag));
        return response.StatusCode;
    }

    /// <summary>A HEAD request.</summary>
    /// <returns>The status code.</returns>
    [Benchmark]
    public HttpStatusCode Head()
    {
        using var response = Send(HttpMethod.Head, HttpStatusCode.OK, _ => { });
        return response.StatusCode;
    }

    /// <summary>The first 100 bytes.</summary>
    /// <returns>The body length.</returns>
    [Benchmark]
    public int Range()
    {
        using var response = Send(HttpMethod.Get, HttpStatusCode.PartialContent, r =>
            r.Headers.Range = new RangeHeaderValue(0, 99)
        );
        return response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult().Length;
    }

    /// <summary>The whole file.</summary>
    [Benchmark]
    public void Full()
    {
        using var response = Send(HttpMethod.Get, HttpStatusCode.OK, _ => { });
        response.Content.CopyToAsync(Stream.Null).GetAwaiter().GetResult();
    }

    private HttpResponseMessage Send(HttpMethod method, HttpStatusCode expected, Action<HttpRequestMessage> prepare) =>
        SendAsync(method, expected, prepare, CancellationToken.None).GetAwaiter().GetResult();

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        HttpStatusCode expected,
        Action<HttpRequestMessage> prepare,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(method, new Uri(Address, UriKind.Relative));
        prepare(request);
        var response = await _site
            .Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);
        if (response.StatusCode != expected)
        {
            throw new InvalidOperationException($"{method} answered {(int)response.StatusCode}.");
        }

        return response;
    }
}
