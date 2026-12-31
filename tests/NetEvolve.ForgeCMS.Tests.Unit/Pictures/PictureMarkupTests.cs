namespace NetEvolve.ForgeCMS.Tests.Unit.Pictures;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Pictures;

public class PictureMarkupTests
{
    private static readonly Placement Hero = new("hero", new AspectRatio(2, 1), [320, 640]);
    private static readonly AssetPath Original = new("media/photo.jpg");

    internal static AssetInfo Variant(string path) =>
        new()
        {
            Id = new AssetId(Guid.NewGuid()),
            Path = new AssetPath(path),
            ContentType = path.EndsWith(".avif", StringComparison.Ordinal) ? "image/avif" : "image/webp",
            Length = 1,
            Version = new AssetVersion("1"),
            LastModified = DateTimeOffset.UnixEpoch,
        };

    private static AssetInfo[] Both() =>
        [
            Variant("media/_variants/photo.jpg/hero-640.webp"),
            Variant("media/_variants/photo.jpg/hero-320.avif"),
            Variant("media/_variants/photo.jpg/hero-320.webp"),
            Variant("media/_variants/photo.jpg/hero-640.avif"),
        ];

    [Test]
    public async Task Build_WithAvifAndWebp_MatchesSnapshot(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await Verify(
            PictureMarkup.Build(Original, Hero, Both(), "A cat", PictureMarkup.DefaultSizes, false, null),
            "html"
        );
    }

    [Test]
    public async Task Build_WithOnlyWebp_HasNoAvifSource(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var html = PictureMarkup.Build(
            Original,
            Hero,
            Both().Where(v => v.ContentType == "image/webp").ToArray(),
            "A cat",
            PictureMarkup.DefaultSizes,
            false,
            null
        );

        using (Assert.Multiple())
        {
            _ = await Assert.That(html).DoesNotContain("avif");
            _ = await Verify(html, "html");
        }
    }

    [Test]
    public async Task Build_WithOnlyAvif_KeepsTheOriginalAsFallbackSource(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var html = PictureMarkup.Build(
            Original,
            Hero,
            Both().Where(v => v.ContentType == "image/avif").ToArray(),
            "A cat",
            PictureMarkup.DefaultSizes,
            false,
            null
        );

        _ = await Assert.That(html).Contains("<img src=\"/media/photo.jpg\"");
    }

    [Test]
    public async Task Build_WithoutVariants_FallsBackToThePlainOriginal(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var html = PictureMarkup.Build(Original, Hero, [], "A cat", PictureMarkup.DefaultSizes, false, null);

        using (Assert.Multiple())
        {
            _ = await Assert.That(html).DoesNotContain("<picture");
            _ = await Verify(html, "html");
        }
    }

    [Test]
    public async Task Build_WithAnUnknownPlacement_FallsBackToThePlainOriginal(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var html = PictureMarkup.Build(Original, null, Both(), "A cat", PictureMarkup.DefaultSizes, false, null);

        using (Assert.Multiple())
        {
            _ = await Assert.That(html).DoesNotContain("<picture");
            _ = await Verify(html, "html");
        }
    }

    [Test]
    public async Task Build_IgnoresVariantsOfOtherPlacementsAndForeignFiles(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        AssetInfo[] variants =
        [
            Variant("media/_variants/photo.jpg/card-320.webp"),
            Variant("media/_variants/photo.jpg/hero-x.webp"),
            Variant("media/_variants/photo.jpg/hero.webp"),
            Variant("media/_variants/photo.jpg/hero-0.webp"),
            Variant("media/_variants/photo.jpg/hero-320.gif"),
            Variant("media/_variants/photo.jpg/hero-320.webp"),
        ];

        var html = PictureMarkup.Build(Original, Hero, variants, "A cat", PictureMarkup.DefaultSizes, false, null);

        using (Assert.Multiple())
        {
            _ = await Assert.That(html).Contains("srcset=\"/media/_variants/photo.jpg/hero-320.webp 320w\"");
            _ = await Assert.That(html).DoesNotContain("card");
        }
    }

    [Test]
    public async Task Build_Eager_MatchesSnapshot(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var html = PictureMarkup.Build(Original, Hero, Both(), "A cat", PictureMarkup.DefaultSizes, true, "hero-image");

        using (Assert.Multiple())
        {
            _ = await Assert.That(html).Contains("loading=\"eager\"");
            _ = await Verify(html, "html");
        }
    }

    [Test]
    public async Task Build_WithCustomSizes_UsesThem(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var html = PictureMarkup.Build(Original, Hero, Both(), "A cat", "(min-width: 60em) 50vw, 100vw", false, null);

        _ = await Verify(html, "html");
    }

    [Test]
    public async Task Build_EncodesAltPathAndClass(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = new AssetPath("media/a b\"<c>&d.jpg");
        AssetInfo[] variants = [Variant("media/_variants/a b\"<c>&d.jpg/hero-320.webp")];

        var html = PictureMarkup.Build(path, Hero, variants, "\"><script>x()</script> & 'q'", "100vw", false, "a\"b");

        using (Assert.Multiple())
        {
            _ = await Assert.That(html).DoesNotContain("<script");
            _ = await Assert.That(html).DoesNotContain("<c>");
            _ = await Verify(html, "html");
        }
    }

    [Test]
    public async Task Build_WithAnEmptyAlt_KeepsTheAttribute(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var html = PictureMarkup.Build(Original, Hero, [], string.Empty, PictureMarkup.DefaultSizes, false, null);

        _ = await Assert.That(html).Contains("alt=\"\"");
    }

    [Test]
    public async Task Build_WithANullAlt_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert
            .That(() => PictureMarkup.Build(Original, Hero, [], null!, PictureMarkup.DefaultSizes, false, null))
            .Throws<ArgumentNullException>();
    }
}
