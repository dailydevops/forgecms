namespace NetEvolve.ForgeCMS.Tests.Unit.Variants;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Abstractions.Processing;
using NetEvolve.ForgeCMS.Variants;

public class VariantPlannerTests
{
    private static readonly Placement Hero = new("hero", new AspectRatio(16, 9), [320, 640]);
    private static readonly Placement Card = new("card", new AspectRatio(1, 1), [100]);

    [Test]
    public async Task Naming_FolderIsASiblingOfTheOriginal(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var nested = new AssetPath("media/2026/photo.jpg");
        var root = new AssetPath("photo.jpg");

        using (Assert.Multiple())
        {
            _ = await Assert.That(VariantNaming.FolderOf(nested)).IsEqualTo("media/2026/_variants/photo.jpg/");
            _ = await Assert.That(VariantNaming.FolderOf(root)).IsEqualTo("_variants/photo.jpg/");
            _ = await Assert
                .That(VariantNaming.For(nested, "hero", 640, ImageFormat.Avif).Value)
                .IsEqualTo("media/2026/_variants/photo.jpg/hero-640.avif");
            _ = await Assert
                .That(VariantNaming.For(nested, "hero", 640, ImageFormat.WebP).Value)
                .IsEqualTo("media/2026/_variants/photo.jpg/hero-640.webp");
            _ = await Assert
                .That(VariantNaming.CropOf(nested).Value)
                .IsEqualTo("media/2026/_variants/photo.jpg/crop.json");
        }
    }

    [Test]
    public async Task Naming_IsVariantPath_RecognizesTheFolder(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using (Assert.Multiple())
        {
            _ = await Assert
                .That(VariantNaming.IsVariantPath(new AssetPath("media/_variants/a.jpg/x-1.webp")))
                .IsTrue();
            _ = await Assert.That(VariantNaming.IsVariantPath(VariantNaming.Marker)).IsTrue();
            _ = await Assert.That(VariantNaming.IsVariantPath(new AssetPath("media/photo.jpg"))).IsFalse();
            _ = await Assert.That(VariantNaming.IsVariantPath(new AssetPath("media/my_variants/a.jpg"))).IsFalse();
        }
    }

    [Test]
    public async Task Naming_DifferentInputs_NeverShareAPath(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var a = new AssetPath("media/a.jpg");
        var b = new AssetPath("media/b.jpg");
        var paths = new[]
        {
            VariantNaming.For(a, "hero", 1, ImageFormat.WebP),
            VariantNaming.For(a, "hero-1", 2, ImageFormat.WebP),
            VariantNaming.For(a, "hero", 12, ImageFormat.WebP),
            VariantNaming.For(a, "hero", 1, ImageFormat.Avif),
            VariantNaming.For(b, "hero", 1, ImageFormat.WebP),
        };

        _ = await Assert.That(paths.Select(p => p.Value).Distinct().Count()).IsEqualTo(paths.Length);
    }

    [Test]
    public async Task Plan_IsEverySizeInBothFormats(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var plan = VariantPlanner.Plan(new AssetPath("media/photo.jpg"), [Hero, Card]);

        _ = await Verify(string.Join('\n', plan.Select(s => s.Path.Value)), "txt");
        _ = await Assert.That(plan.Count).IsEqualTo((2 * 2) + (1 * 2));
    }

    [Test]
    [Arguments(200, 100, 16, 9, 11, 0, 178, 100)]
    [Arguments(100, 200, 1, 1, 0, 50, 100, 100)]
    [Arguments(160, 90, 16, 9, 0, 0, 160, 90)]
    [Arguments(1, 1000, 16, 9, 0, 499, 1, 1)]
    public async Task CropRect_WithoutRegion_IsCenteredInTheImage(
        int imageW,
        int imageH,
        int ratioW,
        int ratioH,
        int x,
        int y,
        int w,
        int h,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var rect = VariantPlanner.CropRect(imageW, imageH, new AspectRatio(ratioW, ratioH), null);

        _ = await Assert.That(rect).IsEqualTo((x, y, w, h));
    }

    [Test]
    public async Task CropRect_WithRegion_IsCenteredInTheRegion(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var rect = VariantPlanner.CropRect(400, 300, new AspectRatio(1, 1), new ImageCrop(100, 50, 200, 100));

        _ = await Assert.That(rect).IsEqualTo((150, 50, 100, 100));
    }

    [Test]
    public async Task CropRect_RegionOutsideTheImage_FallsBackToTheWholeImage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var rect = VariantPlanner.CropRect(100, 100, new AspectRatio(1, 1), new ImageCrop(90, 90, 50, 50));

        _ = await Assert.That(rect).IsEqualTo((0, 0, 100, 100));
    }

    [Test]
    public async Task Hash_ChangesOnlyWithTheDefinitions(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var baseline = VariantPlanner.Hash([Hero, Card]);

        using (Assert.Multiple())
        {
            _ = await Assert.That(VariantPlanner.Hash([Card, Hero])).IsEqualTo(baseline);
            _ = await Assert
                .That(VariantPlanner.Hash([new Placement("hero", new AspectRatio(16, 9), [320, 640]), Card]))
                .IsEqualTo(baseline);
            _ = await Assert
                .That(VariantPlanner.Hash([new Placement("hero", new AspectRatio(16, 9), [320, 800]), Card]))
                .IsNotEqualTo(baseline);
            _ = await Assert
                .That(VariantPlanner.Hash([new Placement("hero", new AspectRatio(4, 3), [320, 640]), Card]))
                .IsNotEqualTo(baseline);
            _ = await Assert.That(VariantPlanner.Hash([Hero])).IsNotEqualTo(baseline);
        }
    }
}
