namespace NetEvolve.ForgeCMS.Tests.Unit.Http;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticAssets;
using NetEvolve.ForgeCMS.Http;

public class StaticAssetMapTests
{
    private static Endpoint Asset(string route, string label) =>
        new(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(
                new StaticAssetDescriptor
                {
                    Route = route,
                    AssetPath = "a.css",
                    Properties = [new StaticAssetProperty("label", label)],
                }
            ),
            route
        );

    [Test]
    public async Task From_RouteListedTwice_AddsItOnceAndTheFirstDescriptorWins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var assets = StaticAssetMap.From([Asset("a.1111.css", "first.css"), Asset("a.1111.css", "second.css")]);

        _ = await Assert.That(assets["first.css"]).IsEqualTo("a.1111.css");
        _ = await Assert.That(assets["second.css"]).IsEqualTo("second.css");
    }

    [Test]
    public async Task From_RoutesDifferingInCase_AreDistinctRoutes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var assets = StaticAssetMap.From([Asset("a.1111.css", "x.css"), Asset("A.1111.css", "y.css")]);

        _ = await Assert.That(assets["x.css"]).IsEqualTo("a.1111.css");
        _ = await Assert.That(assets["y.css"]).IsEqualTo("A.1111.css");
    }

    [Test]
    public async Task From_LabelRepeatedInAnotherCase_KeepsTheFirstRoute(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var assets = StaticAssetMap.From([Asset("a.1111.css", "x.css"), Asset("a.2222.css", "X.CSS")]);

        _ = await Assert.That(assets["x.css"]).IsEqualTo("a.1111.css");
    }

    [Test]
    public async Task From_DescriptorWithoutLabel_IsAddedOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var plain = new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new StaticAssetDescriptor { Route = "p.css", AssetPath = "p.css" }),
            "p"
        );

        var assets = StaticAssetMap.From([plain, plain]);

        _ = await Assert.That(assets["p.css"]).IsEqualTo("p.css");
    }
}
