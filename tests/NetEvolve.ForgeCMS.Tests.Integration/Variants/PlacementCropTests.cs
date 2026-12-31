namespace NetEvolve.ForgeCMS.Tests.Integration.Variants;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Abstractions.Processing;
using NetEvolve.ForgeCMS.Abstractions.Variants;
using NetEvolve.ForgeCMS.Admin.Crop;
using NetEvolve.ForgeCMS.Variants;

/// <summary>The crop of one placement, saved through the crop workflow of the admin, with the flat-file store and the real image processor.</summary>
public class PlacementCropTests
{
    private static readonly Placement Hero = new("hero", new AspectRatio(2, 1), [32, 64]);
    private static readonly Placement Card = new("card", new AspectRatio(1, 1), [16]);
    private const string Original = "media/photo.png";
    private const string CardVariant = "media/_variants/photo.png/card-16.webp";

    private sealed class Everyone : ICurrentActorService, ICmsAuthorizer
    {
        public ValueTask<CmsActor?> GetActorAsync(CancellationToken ct) =>
            ValueTask.FromResult<CmsActor?>(new CmsActor("synthetic-editor"));

        public ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct) =>
            ValueTask.FromResult(true);
    }

    private static CropWorkflow Workflow(IServiceScope scope)
    {
        var services = scope.ServiceProvider;
        var everyone = new Everyone();
        return new CropWorkflow(
            services.GetRequiredService<IAssetStore>(),
            services.GetRequiredService<IAssetCropService>(),
            services.GetRequiredService<IPlacementCatalog>(),
            everyone,
            everyone,
            services.GetRequiredService<IAuditStore>(),
            TimeProvider.System,
            NullLogger<CropWorkflow>.Instance,
            services.GetRequiredService<IAssetProcessor>()
        );
    }

    private static async Task DeleteVariantsAsync(VariantHarness harness, string placement, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        foreach (var variant in await harness.VariantsAsync(Original, ct))
        {
            if (variant.Path.Value.Contains($"/{placement}-", StringComparison.Ordinal))
            {
                await harness.Store.DeleteAsync(variant.Path, variant.Version, ct);
            }
        }
    }

    [Test]
    public async Task SavingTheCropOfOnePlacement_RegeneratesOnlyThatPlacement(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Hero, Card);
        _ = await harness.UploadAsync(Original, VariantHarness.Png(200, 100), "image/png", cancellationToken);
        await harness.DrainAsync(cancellationToken);
        var centered = VariantHarness.Average(await harness.ReadAsync(CardVariant, cancellationToken), 2);
        // A variant that a regeneration would write again is gone: whatever is back afterwards was written by the crop's job.
        await DeleteVariantsAsync(harness, "hero", cancellationToken);

        string? error;
        using (var scope = harness.Scope())
        {
            error = await Workflow(scope).SaveAsync(Original, "card", new CropRect(0, 0, 100, 100), cancellationToken);
        }

        await harness.DrainAsync(cancellationToken);
        var variants = (await harness.VariantsAsync(Original, cancellationToken)).Select(v => v.Path.Value).ToArray();
        var cropped = VariantHarness.Average(await harness.ReadAsync(CardVariant, cancellationToken), 2);
        using (Assert.Multiple())
        {
            _ = await Assert.That(error).IsNull();
            // The centered section is half red, half blue; the stored crop is the red half only.
            _ = await Assert.That(centered).IsGreaterThan(60);
            _ = await Assert.That(cropped).IsLessThan(20);
            _ = await Assert.That(variants.Any(v => v.Contains("/card-16.avif", StringComparison.Ordinal))).IsTrue();
            _ = await Assert.That(variants.Any(v => v.Contains("/hero-", StringComparison.Ordinal))).IsFalse();
        }

        // The crop of the other placement is regenerated on its own, and the card keeps what it has.
        await DeleteVariantsAsync(harness, "card", cancellationToken);
        using (var scope = harness.Scope())
        {
            error = await Workflow(scope).SaveAsync(Original, "hero", new CropRect(100, 0, 100, 50), cancellationToken);
        }

        await harness.DrainAsync(cancellationToken);
        var after = (await harness.VariantsAsync(Original, cancellationToken)).Select(v => v.Path.Value).ToArray();
        var hero = VariantHarness.Average(
            await harness.ReadAsync("media/_variants/photo.png/hero-32.webp", cancellationToken),
            0
        );
        using (Assert.Multiple())
        {
            _ = await Assert.That(error).IsNull();
            _ = await Assert.That(after.Count(v => v.Contains("/hero-", StringComparison.Ordinal))).IsEqualTo(4);
            _ = await Assert.That(after.Any(v => v.Contains("/card-", StringComparison.Ordinal))).IsFalse();
            // The right half of the image is blue.
            _ = await Assert.That(hero).IsLessThan(20);
        }
    }

    [Test]
    public async Task TheCropsOfAllPlacements_AreKeptTogether(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Hero, Card);
        _ = await harness.UploadAsync(Original, VariantHarness.Png(200, 100), "image/png", cancellationToken);
        await harness.DrainAsync(cancellationToken);

        using var scope = harness.Scope();
        var crops = scope.ServiceProvider.GetRequiredService<IAssetCropService>();
        await crops.SaveCropAsync(new AssetPath(Original), "card", new CropRect(0, 0, 100, 100), cancellationToken);
        await crops.SaveCropAsync(new AssetPath(Original), "hero", new CropRect(100, 0, 100, 50), cancellationToken);
        var saved = await crops.GetCropsAsync(new AssetPath(Original), cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(saved["card"]).IsEqualTo(new CropRect(0, 0, 100, 100));
            _ = await Assert.That(saved["hero"]).IsEqualTo(new CropRect(100, 0, 100, 50));
        }
    }

    [Test]
    public async Task TheOlderSingleCrop_StaysTheDefaultOfEveryPlacement(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Hero, Card);
        _ = await harness.UploadAsync(Original, VariantHarness.Png(200, 100), "image/png", cancellationToken);
        using var scope = harness.Scope();
        await scope
            .ServiceProvider.GetRequiredService<IVariantCropService>()
            .SaveCropAsync(new AssetPath(Original), new ImageCrop(0, 0, 100, 100), cancellationToken);
        var crops = scope.ServiceProvider.GetRequiredService<IAssetCropService>();

        var before = await crops.GetCropsAsync(new AssetPath(Original), cancellationToken);
        await crops.SaveCropAsync(new AssetPath(Original), "hero", new CropRect(100, 0, 100, 50), cancellationToken);
        var after = await crops.GetCropsAsync(new AssetPath(Original), cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(before["card"]).IsEqualTo(new CropRect(0, 0, 100, 100));
            _ = await Assert.That(before["hero"]).IsEqualTo(new CropRect(0, 0, 100, 100));
            _ = await Assert.That(after["hero"]).IsEqualTo(new CropRect(100, 0, 100, 50));
            _ = await Assert.That(after["card"]).IsEqualTo(new CropRect(0, 0, 100, 100));
        }
    }

    [Test]
    public async Task ACropOutsideTheImage_IsRefusedAndNothingIsQueued(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = new VariantHarness(Hero, Card);
        _ = await harness.UploadAsync(Original, VariantHarness.Png(200, 100), "image/png", cancellationToken);
        await harness.DrainAsync(cancellationToken);

        using var scope = harness.Scope();
        var error = await Workflow(scope)
            .SaveAsync(Original, "card", new CropRect(150, 0, 100, 100), cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(error).IsEqualTo("CropOutOfBounds");
            _ = await Assert.That(harness.Queue.Reader.TryRead(out _)).IsFalse();
        }
    }
}
