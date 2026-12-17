namespace NetEvolve.ForgeCMS.Tests.Integration.Http;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticAssets;
using Microsoft.Extensions.DependencyInjection;

public class StaticAssetMapTests
{
    private const string Key = "_content/Synthetic.Theme/theme.css";

    private static void MapAsset(WebApplication app, string hashed) =>
        _ = app.MapGet("/" + hashed, () => Results.Content("body{}", "text/css"))
            .WithMetadata(
                new StaticAssetDescriptor
                {
                    Route = hashed,
                    AssetPath = "theme.css",
                    Properties = [new StaticAssetProperty("label", Key)],
                }
            );

    [Test]
    [Arguments("_content/Synthetic.Theme/theme.aaaa1111.css")]
    [Arguments("_content/Synthetic.Theme/theme.bbbb2222.css")]
    public async Task Collection_MapsLabelToTheFingerprintedRoute(string hashed, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(a => MapAsset(a, hashed), cancellationToken: ct);

        var assets = host.Services.GetRequiredService<ResourceAssetCollection>();

        _ = await Assert.That(assets[Key]).IsEqualTo(hashed);
    }

    [Test]
    public async Task Collection_WithoutStaticAssets_ReturnsTheKeyUnchanged(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(cancellationToken: ct);

        var assets = host.Services.GetRequiredService<ResourceAssetCollection>();

        _ = await Assert.That(assets[Key]).IsEqualTo(Key);
    }

    [Test]
    public async Task Collection_IgnoresVariantsWithSelectorsAndEmptyRoutes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(
            app =>
            {
                _ = app.MapGet("/variant", () => Results.Ok())
                    .WithMetadata(
                        new StaticAssetDescriptor
                        {
                            Route = "variant.gz",
                            AssetPath = "variant",
                            Selectors = [new StaticAssetSelector("Content-Encoding", "gzip", "1.0")],
                            Properties = [new StaticAssetProperty("label", "variant")],
                        }
                    );
                _ = app.MapGet("/empty", () => Results.Ok())
                    .WithMetadata(
                        new StaticAssetDescriptor
                        {
                            Route = "",
                            AssetPath = "empty",
                            Properties = [new StaticAssetProperty("label", "empty")],
                        }
                    );
            },
            cancellationToken: ct
        );

        var assets = host.Services.GetRequiredService<ResourceAssetCollection>();

        _ = await Assert.That(assets["variant"]).IsEqualTo("variant");
        _ = await Assert.That(assets["empty"]).IsEqualTo("empty");
    }

    [Test]
    public async Task Host_WithTheSameAssetMappedTwice_StillRendersPages(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        const string hashed = "_content/Synthetic.Theme/theme.aaaa1111.css";
        // The test host has no static asset manifest: the double mapping of MapStaticAssets and MapForgeCmsAdmin is built with real descriptors.
        await using var host = await HttpHost.StartAsync(
            a =>
            {
                MapAsset(a, hashed);
                MapAsset(a, hashed);
            },
            cancellationToken: ct
        );

        var assets = host.Services.GetRequiredService<ResourceAssetCollection>();
        var page = await host.GetAsync("/", cancellationToken: ct);

        _ = await Assert.That(assets[Key]).IsEqualTo(hashed);
        _ = await Assert.That(page.Status).IsEqualTo(200);
    }
}
