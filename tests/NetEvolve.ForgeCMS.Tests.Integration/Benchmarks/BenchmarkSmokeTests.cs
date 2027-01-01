extern alias Benchmarks;

namespace NetEvolve.ForgeCMS.Tests.Integration.Benchmarks;

using System.Net;
using Benchmarks::NetEvolve.ForgeCMS.Benchmarks.Assets;
using Benchmarks::NetEvolve.ForgeCMS.Benchmarks.Caching;
using Benchmarks::NetEvolve.ForgeCMS.Benchmarks.Rendering;
using Benchmarks::NetEvolve.ForgeCMS.Benchmarks.Store;

/// <summary>Runs every new benchmark method once, so a crash shows up in the test run and not first in CI.</summary>
public class BenchmarkSmokeTests
{
    [Test]
    public async Task PageRenderingBenchmarks_EveryMethod_ReturnsHtml(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var benchmarks = new PageRenderingBenchmarks();
        benchmarks.Setup();
        try
        {
            _ = await Assert.That(benchmarks.PostCacheMiss()).Contains("Post 1");
            _ = await Assert.That(benchmarks.PostCacheHit()).Contains("Post 1");
            _ = await Assert.That(benchmarks.ListCacheMiss()).Contains("Post 25");
            _ = await Assert.That(benchmarks.ListCacheHit()).Contains("Post 25");
        }
        finally
        {
            benchmarks.Cleanup();
        }
    }

    [Test]
    public async Task AssetDeliveryBenchmarks_EveryMethod_ServesTheAsset(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var benchmarks = new AssetDeliveryBenchmarks { Size = 100 * 1024 };
        // Setup and every method fail on an unexpected status code.
        benchmarks.Setup();
        try
        {
            _ = await Assert.That(benchmarks.NotModified()).IsEqualTo(HttpStatusCode.NotModified);
            _ = await Assert.That(benchmarks.Head()).IsEqualTo(HttpStatusCode.OK);
            _ = await Assert.That(benchmarks.Range()).IsEqualTo(100);
            benchmarks.Full();
        }
        finally
        {
            benchmarks.Cleanup();
        }
    }

    [Test]
    public async Task PageCacheHitBenchmarks_EveryMethod_AnswersFromTheCache(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var benchmarks = new PageCacheHitBenchmarks { BodyBytes = 10 * 1024 };
        // Setup fails when the page is not publicly cacheable.
        benchmarks.Setup();
        try
        {
            _ = await Assert.That(benchmarks.Hit()).IsEqualTo(HttpStatusCode.OK);
            _ = await Assert.That(benchmarks.HitNotModified()).IsEqualTo(HttpStatusCode.NotModified);
        }
        finally
        {
            benchmarks.Cleanup();
        }
    }

    [Test]
    [Arguments(100)]
    [Arguments(1000)]
    public async Task ContentStoreBenchmarks_EveryMethod_RunsOnce(int itemCount, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var benchmarks = new ContentStoreBenchmarks { ItemCount = itemCount };
        benchmarks.Setup();
        try
        {
            _ = await Assert.That(benchmarks.ReadSingle()).IsNotNull();
            var page = benchmarks.QueryPage();
            _ = await Assert.That(page.TotalCount).IsEqualTo(itemCount);
            _ = await Assert.That(page.Items.Count).IsEqualTo(10);
            _ = await Assert.That(benchmarks.TagFilter()).Contains("<h1>bench</h1>");
            benchmarks.IndexColdBuild();
        }
        finally
        {
            benchmarks.Cleanup();
        }
    }
}
