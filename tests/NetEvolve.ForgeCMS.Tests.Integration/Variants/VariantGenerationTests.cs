namespace NetEvolve.ForgeCMS.Tests.Integration.Variants;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Variants;

public class VariantGenerationTests
{
    private static readonly Placement Hero = new("hero", new AspectRatio(2, 1), [32, 64]);
    private static readonly Placement Card = new("card", new AspectRatio(1, 1), [16, 400]);
    private const string Original = "media/photo.png";

    [Test]
    public async Task Upload_ProducesEverySizeInBothFormatsForEveryPlacement(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Hero, Card);

        _ = await harness.UploadAsync(Original, VariantHarness.Png(120, 100), "image/png", cancellationToken);
        await harness.DrainAsync(cancellationToken);

        var variants = await harness.VariantsAsync(Original, cancellationToken);
        var expected = (Hero.Sizes.Count + Card.Sizes.Count) * 2;
        using (Assert.Multiple())
        {
            _ = await Assert.That(variants.Count).IsEqualTo(expected);
            _ = await Assert.That(variants.Count(v => v.ContentType == "image/webp")).IsEqualTo(expected / 2);
            _ = await Assert.That(variants.Count(v => v.ContentType == "image/avif")).IsEqualTo(expected / 2);
            _ = await Assert
                .That(
                    VariantHarness.SizeOf(
                        await harness.ReadAsync("media/_variants/photo.png/hero-32.webp", cancellationToken)
                    )
                )
                .IsEqualTo((32, 16));
            // 400 is above the 100 pixels of the square section: the variant is not enlarged.
            _ = await Assert
                .That(
                    VariantHarness.SizeOf(
                        await harness.ReadAsync("media/_variants/photo.png/card-400.avif", cancellationToken)
                    )
                )
                .IsEqualTo((100, 100));
        }
    }

    [Test]
    public async Task Generate_Twice_IsIdempotent(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Hero);
        _ = await harness.UploadAsync(Original, VariantHarness.Png(120, 100), "image/png", cancellationToken);
        await harness.DrainAsync(cancellationToken);

        using var scope = harness.Scope();
        var ok = await scope
            .ServiceProvider.GetRequiredService<VariantService>()
            .GenerateAsync(new AssetPath(Original), cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(ok).IsTrue();
            _ = await Assert.That((await harness.VariantsAsync(Original, cancellationToken)).Count).IsEqualTo(4);
        }
    }

    [Test]
    public async Task Upload_OfANonImage_ProducesNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Hero);

        _ = await harness.UploadAsync("media/readme.txt", "hello"u8.ToArray(), "text/plain", cancellationToken);
        await harness.DrainAsync(cancellationToken);

        _ = await Assert.That((await harness.VariantsAsync("media/readme.txt", cancellationToken)).Count).IsEqualTo(0);
    }

    [Test]
    public async Task Upload_OfACorruptImage_FailsQuietly(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Hero);
        var broken = VariantHarness.Png(120, 100)[..40];

        _ = await harness.UploadAsync("media/broken.png", broken, "image/png", cancellationToken);
        await harness.DrainAsync(cancellationToken);

        _ = await Assert.That((await harness.VariantsAsync("media/broken.png", cancellationToken)).Count).IsEqualTo(0);
    }

    [Test]
    public async Task Delete_OfTheOriginal_DeletesItsVariantsOnly(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Hero);
        _ = await harness.UploadAsync(Original, VariantHarness.Png(120, 100), "image/png", cancellationToken);
        _ = await harness.UploadAsync("media/other.png", VariantHarness.Png(120, 100), "image/png", cancellationToken);
        await harness.DrainAsync(cancellationToken);

        await harness.DeleteAsync(new AssetPath(Original), cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That((await harness.VariantsAsync(Original, cancellationToken)).Count).IsEqualTo(0);
            _ = await Assert
                .That((await harness.VariantsAsync("media/other.png", cancellationToken)).Count)
                .IsEqualTo(4);
        }
    }

    [Test]
    public async Task SaveCrop_RegeneratesTheVariantsFromTheCrop(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Card);
        _ = await harness.UploadAsync(Original, VariantHarness.Png(200, 100), "image/png", cancellationToken);
        await harness.DrainAsync(cancellationToken);
        var path = "media/_variants/photo.png/card-16.webp";
        var centered = VariantHarness.Average(await harness.ReadAsync(path, cancellationToken), 2);

        using (var scope = harness.Scope())
        {
            await scope
                .ServiceProvider.GetRequiredService<IVariantCropService>()
                .SaveCropAsync(new AssetPath(Original), new ImageCrop(0, 0, 100, 100), cancellationToken);
        }

        await harness.DrainAsync(cancellationToken);
        var cropped = VariantHarness.Average(await harness.ReadAsync(path, cancellationToken), 2);
        using (Assert.Multiple())
        {
            // The centered section is half red, half blue; the stored crop is the red half only.
            _ = await Assert.That(centered).IsGreaterThan(60);
            _ = await Assert.That(cropped).IsLessThan(20);
            _ = await Assert.That((await harness.VariantsAsync(Original, cancellationToken)).Count).IsEqualTo(4);
        }
    }

    [Test]
    public async Task SaveCrop_ForAVariantPath_IsRejected(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Card);
        using var scope = harness.Scope();
        var service = scope.ServiceProvider.GetRequiredService<IVariantCropService>();

        using (Assert.Multiple())
        {
            _ = await Assert
                .That(async () =>
                    await service.SaveCropAsync(
                        new AssetPath("media/_variants/a.png/card-16.webp"),
                        new ImageCrop(0, 0, 1, 1),
                        cancellationToken
                    )
                )
                .Throws<ArgumentException>();
            _ = await Assert
                .That(async () =>
                    await service.SaveCropAsync(new AssetPath(Original), new ImageCrop(0, 0, 0, 1), cancellationToken)
                )
                .Throws<ArgumentException>();
        }
    }

    [Test]
    public async Task PlacementChange_RegeneratesAllVariantsOnTheNextStart(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Hero);
        _ = await harness.UploadAsync(Original, VariantHarness.Png(120, 100), "image/png", cancellationToken);
        _ = await harness.UploadAsync("media/other.png", VariantHarness.Png(120, 100), "image/png", cancellationToken);
        await harness.Worker.QueueRegenerationIfPlacementsChangedAsync(cancellationToken); // first start: no record yet
        await harness.DrainAsync(cancellationToken);
        await harness.Worker.QueueRegenerationIfPlacementsChangedAsync(cancellationToken); // same placements
        var queuedForSame = harness.Queue.Reader.TryRead(out _);

        harness.Reopen(Card); // hero removed, card added
        await harness.Worker.QueueRegenerationIfPlacementsChangedAsync(cancellationToken);
        await harness.DrainAsync(cancellationToken);
        await harness.Worker.QueueRegenerationIfPlacementsChangedAsync(cancellationToken); // recorded now
        var queuedAfter = harness.Queue.Reader.TryRead(out _);

        var variants = await harness.VariantsAsync(Original, cancellationToken);
        using (Assert.Multiple())
        {
            _ = await Assert.That(queuedForSame).IsFalse();
            _ = await Assert.That(queuedAfter).IsFalse();
            _ = await Assert.That(variants.Count).IsEqualTo(4);
            _ = await Assert
                .That(variants.All(v => v.Path.Value.Contains("/card-", StringComparison.Ordinal)))
                .IsTrue();
            _ = await Assert
                .That((await harness.VariantsAsync("media/other.png", cancellationToken)).Count)
                .IsEqualTo(4);
        }
    }

    [Test]
    public async Task Worker_GeneratesInTheBackgroundAfterTheUpload(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Hero);
        var worker = harness.Worker;
        await worker.StartAsync(cancellationToken);
        try
        {
            _ = await harness.UploadAsync(Original, VariantHarness.Png(120, 100), "image/png", cancellationToken);

            var count = 0;
            for (var i = 0; i < 300 && count < 4; i++)
            {
                await Task.Delay(100, cancellationToken);
                count = (await harness.VariantsAsync(Original, cancellationToken)).Count;
            }

            _ = await Assert.That(count).IsEqualTo(4);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }
}
