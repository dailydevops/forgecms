namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Crop;

using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Abstractions.Variants;
using NetEvolve.ForgeCMS.Admin.Crop;

public class CropMathTests
{
    private static readonly AspectRatio Wide = new(16, 9);
    private static readonly AspectRatio Square = new(1, 1);

    [Test]
    public async Task Start_WithoutASavedCrop_IsTheCenteredSectionOfTheImage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var wide = CropMath.Start(1600, 1600, Wide, null);
        var tall = CropMath.Start(300, 1000, Square, null);

        using (Assert.Multiple())
        {
            _ = await Assert.That(wide).IsEqualTo(new CropRect(0, 350, 1600, 900));
            _ = await Assert.That(tall).IsEqualTo(new CropRect(0, 350, 300, 300));
        }
    }

    // What is saved unchanged is cut again by generation: the result must be the area generation cuts today.
    [Test]
    [Arguments(16, 9)]
    [Arguments(9, 16)]
    [Arguments(1, 1)]
    [Arguments(3, 2)]
    [Arguments(2, 3)]
    [Arguments(3, 4)]
    [Arguments(1, 3)]
    [Arguments(1, 4)]
    [Arguments(7, 1)]
    public async Task Start_SavedUnchanged_KeepsTheGeneratedSection(
        int ratioWidth,
        int ratioHeight,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var ratio = new AspectRatio(ratioWidth, ratioHeight);
        var problems = new List<string>();
        const int ImageWidth = 260;
        const int ImageHeight = 250;
        var regions =
            from width in Enumerable.Range(1, 200)
            from height in Enumerable.Range(1, 200)
            select new CropRect(7, 11, width, height);
        foreach (var saved in regions.Append(null))
        {
            var delivered = CropSection.Of(ImageWidth, ImageHeight, ratio, saved);
            var start = CropMath.Start(ImageWidth, ImageHeight, ratio, saved);
            var kept = CropSection.Of(ImageWidth, ImageHeight, ratio, start);
            var error = CropMath.Validate(start, ImageWidth, ImageHeight, ratio);
            var smallest = CropMath.SmallestWidth(ImageWidth, ImageHeight, ratio);
            if (kept != delivered || error != (start.Width < smallest ? CropMath.TooSmall : null))
            {
                problems.Add($"{saved}: starts {start}, cut {kept} instead of {delivered}, {error}");
            }
        }

        _ = await Assert.That(problems.Take(5)).IsEmpty();
    }

    [Test]
    public async Task Start_KeepsTheRatioForAnyImage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var problems = new List<string>();
        foreach (var (w, h) in new[] { (1001, 777), (50, 4000), (4000, 50), (17, 17), (3, 3) })
        {
            var crop = CropMath.Start(w, h, Wide, null);
            if (CropMath.Validate(crop, w, h, Wide) is { } error)
            {
                problems.Add($"{w}x{h}: {error}");
            }
        }

        _ = await Assert.That(problems).IsEmpty();
    }

    [Test]
    public async Task Move_StopsAtTheEdges(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var crop = new CropRect(10, 10, 100, 100);

        using (Assert.Multiple())
        {
            _ = await Assert.That(CropMath.Move(crop, -50, -50, 400, 300)).IsEqualTo(new CropRect(0, 0, 100, 100));
            _ = await Assert.That(CropMath.Move(crop, 900, 900, 400, 300)).IsEqualTo(new CropRect(300, 200, 100, 100));
            _ = await Assert.That(CropMath.Move(crop, 5, -3, 400, 300)).IsEqualTo(new CropRect(15, 7, 100, 100));
        }
    }

    [Test]
    public async Task WithWidth_KeepsTheRatioAndTheCenter(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var crop = new CropRect(100, 100, 160, 90);

        var larger = CropMath.WithWidth(crop, 200, 1000, 1000, Wide);

        using (Assert.Multiple())
        {
            _ = await Assert.That(larger).IsEqualTo(new CropRect(80, 89, 200, 113));
            _ = await Assert.That(CropMath.Validate(larger, 1000, 1000, Wide)).IsNull();
        }
    }

    [Test]
    public async Task WithWidth_IsClampedToTheImageAndTheMinimum(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var crop = new CropRect(0, 0, 160, 90);

        var huge = CropMath.WithWidth(crop, 99999, 320, 200, Wide);
        var tiny = CropMath.WithWidth(crop, 1, 320, 200, Wide);

        using (Assert.Multiple())
        {
            _ = await Assert.That(huge.Width).IsEqualTo(320);
            _ = await Assert.That(huge.Height).IsEqualTo(180);
            _ = await Assert.That(tiny.Width).IsEqualTo(CropMath.MinWidth);
            _ = await Assert.That(CropMath.Validate(huge, 320, 200, Wide)).IsNull();
            _ = await Assert.That(CropMath.Validate(tiny, 320, 200, Wide)).IsNull();
        }
    }

    [Test]
    public async Task WithWidth_AtTheEdgeStaysInsideTheImage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var crop = new CropRect(300, 100, 100, 100);

        var larger = CropMath.WithWidth(crop, 150, 400, 300, Square);

        _ = await Assert.That(larger).IsEqualTo(new CropRect(250, 75, 150, 150));
    }

    [Test]
    public async Task SmallImage_SmallerThanTheMinimum_UsesTheWholeImage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var crop = CropMath.Start(8, 8, Square, null);
        var shrunk = CropMath.WithWidth(crop, 1, 8, 8, Square);

        using (Assert.Multiple())
        {
            _ = await Assert.That(crop).IsEqualTo(new CropRect(0, 0, 8, 8));
            _ = await Assert.That(shrunk).IsEqualTo(new CropRect(0, 0, 8, 8));
            _ = await Assert.That(CropMath.Validate(shrunk, 8, 8, Square)).IsNull();
        }
    }

    [Test]
    public async Task Normalize_RepairsAnyCrop(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var crop = CropMath.Normalize(new CropRect(-40, 900, 333, 5), 400, 300, Square);

        using (Assert.Multiple())
        {
            _ = await Assert.That(CropMath.Validate(crop, 400, 300, Square)).IsNull();
            _ = await Assert.That(crop.Width).IsEqualTo(300);
        }
    }

    [Test]
    [Arguments(-1, 0, 100, 100, "CropOutOfBounds")]
    [Arguments(0, -1, 100, 100, "CropOutOfBounds")]
    [Arguments(0, 0, 0, 0, "CropOutOfBounds")]
    [Arguments(301, 0, 100, 100, "CropOutOfBounds")]
    [Arguments(0, 201, 100, 100, "CropOutOfBounds")]
    [Arguments(0, 0, 8, 8, "CropTooSmall")]
    [Arguments(0, 0, 100, 60, "CropRatio")]
    [Arguments(0, 0, 100, 100, null)]
    [Arguments(0, 0, 100, 101, null)]
    public async Task Validate_ReportsTheFirstProblem(
        int x,
        int y,
        int width,
        int height,
        string? expected,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert
            .That(CropMath.Validate(new CropRect(x, y, width, height), 400, 300, Square))
            .IsEqualTo(expected);
    }

    [Test]
    public async Task Helpers_RoundToWholePixels(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using (Assert.Multiple())
        {
            _ = await Assert.That(CropMath.HeightFor(1000, Wide)).IsEqualTo(563);
            _ = await Assert.That(CropMath.WidthFor(563, Wide)).IsEqualTo(1001);
            _ = await Assert.That(CropMath.Step(1000)).IsEqualTo(10);
            _ = await Assert.That(CropMath.Step(50)).IsEqualTo(1);
        }
    }
}
