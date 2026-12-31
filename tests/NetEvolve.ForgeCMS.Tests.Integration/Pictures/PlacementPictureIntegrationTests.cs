namespace NetEvolve.ForgeCMS.Tests.Integration.Pictures;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Pictures;
using NetEvolve.ForgeCMS.Tests.Integration.Variants;

public class PlacementPictureIntegrationTests
{
    private static readonly Placement Hero = new("hero", new AspectRatio(2, 1), [32, 64]);

    [Test]
    public async Task Render_ListsExactlyTheVariantsOnDisk(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Hero);
        _ = await harness.UploadAsync("media/photo.png", VariantHarness.Png(120, 100), "image/png", cancellationToken);
        await harness.DrainAsync(cancellationToken);
        var onDisk = (await harness.VariantsAsync("media/photo.png", cancellationToken))
            .Select(v => v.Path.Value)
            .ToList();

        using var scope = harness.Scope();
        var html = await RenderAsync(scope.ServiceProvider, "media/photo.png", cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(onDisk.Count).IsEqualTo(4);
            _ = await Assert
                .That(html)
                .Contains(
                    "<source type=\"image/avif\" srcset=\"/media/_variants/photo.png/hero-32.avif 32w, /media/_variants/photo.png/hero-64.avif 64w\" sizes=\"100vw\">"
                );
            _ = await Assert
                .That(html)
                .Contains(
                    "<source type=\"image/webp\" srcset=\"/media/_variants/photo.png/hero-32.webp 32w, /media/_variants/photo.png/hero-64.webp 64w\" sizes=\"100vw\">"
                );
            _ = await Assert.That(html).Contains("width=\"64\" height=\"32\"");
            foreach (var path in onDisk)
            {
                _ = await Assert.That(html).Contains("/" + path + " ");
            }
        }
    }

    [Test]
    public async Task Render_WithoutVariants_FallsBackToTheOriginal(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Hero);
        _ = await harness.UploadAsync("media/readme.txt", "hello"u8.ToArray(), "text/plain", cancellationToken);
        await harness.DrainAsync(cancellationToken);

        using var scope = harness.Scope();
        var html = await RenderAsync(scope.ServiceProvider, "media/readme.txt", cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(html).DoesNotContain("<picture");
            _ = await Assert.That(html).Contains("src=\"/media/readme.txt\"");
        }
    }

    private static async Task<string> RenderAsync(
        IServiceProvider services,
        string path,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<PlacementPicture>(
                    ParameterView.FromDictionary(
                        new Dictionary<string, object?>
                        {
                            ["AssetPath"] = new AssetPath(path),
                            ["Placement"] = "hero",
                            ["Alt"] = "Synthetic",
                        }
                    )
                )
            ).ToHtmlString()
        );
    }
}
