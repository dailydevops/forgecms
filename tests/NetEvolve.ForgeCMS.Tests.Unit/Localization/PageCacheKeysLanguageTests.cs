namespace NetEvolve.ForgeCMS.Tests.Unit.Localization;

using System.Security.Cryptography;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Rendering;

public class PageCacheKeysLanguageTests
{
    private static readonly ContentId Id = ContentId.New();

    private static PageRoute Page(string path = "pages/a.md") =>
        new(new ContentPath(path), Id, "pages", new Dictionary<string, object?>(), false, null);

    private static string Hash(string identity) =>
        "forge:page:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));

    [Test]
    public async Task SingleLanguageKeys_AreExactlyTheKeysTheyAlwaysWere(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var overview = new SectionOverviewRoute("posts", new ContentPath("posts"), "t", null);

        _ = await Assert
            .That(PageCacheKeys.KeyOf(new ContentTarget(Page(), false)))
            .IsEqualTo(Hash("content\0pages/a.md"));
        _ = await Assert
            .That(PageCacheKeys.KeyOf(new OverviewTarget(overview, "/posts/", 2, false)))
            .IsEqualTo(Hash("overview\0posts\0posts\02"));
        _ = await Assert
            .That(PageCacheKeys.KeyOf(new TermTarget(new TermRoute(TermKind.Tag, "x", "X"), 1)))
            .IsEqualTo(Hash("term\0Tag\0x\01"));
        _ = await Assert
            .That(PageCacheKeys.KeyOf(new TermOverviewTarget(new TermOverviewRoute(TermKind.Tag))))
            .IsEqualTo(Hash("termoverview\0Tag"));
        _ = await Assert
            .That(PageCacheKeys.KeyOf(new ContentTarget(Page(), false), "Production"))
            .IsEqualTo(Hash("Production\0content\0pages/a.md"));
    }

    [Test]
    public async Task Keys_OfAMultilingualSite_CarryLanguageAndFallback(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var overview = new SectionOverviewRoute("posts", new ContentPath("posts"), "t", null);
        var plain = PageCacheKeys.KeyOf(new ContentTarget(Page(), false));
        var english = PageCacheKeys.KeyOf(new ContentTarget(Page(), false) { Language = "en" });
        var german = PageCacheKeys.KeyOf(new ContentTarget(Page(), false) { Language = "de" });
        var germanFallback = PageCacheKeys.KeyOf(
            new ContentTarget(Page(), false) { Language = "de", IsFallback = true }
        );
        var frenchFallback = PageCacheKeys.KeyOf(
            new ContentTarget(Page(), false) { Language = "fr", IsFallback = true }
        );

        _ = await Assert
            .That(new[] { plain, english, german, germanFallback, frenchFallback }.Distinct().Count())
            .IsEqualTo(5);
        _ = await Assert
            .That(PageCacheKeys.KeyOf(new OverviewTarget(overview, "/posts/", 1, false) { Language = "de" }))
            .IsNotEqualTo(PageCacheKeys.KeyOf(new OverviewTarget(overview, "/posts/", 1, false) { Language = "en" }));
        _ = await Assert
            .That(PageCacheKeys.KeyOf(new TermTarget(new TermRoute(TermKind.Tag, "x", "X"), 1) { Language = "de" }))
            .IsNotEqualTo(
                PageCacheKeys.KeyOf(new TermTarget(new TermRoute(TermKind.Tag, "x", "X"), 1) { Language = "en" })
            );
        _ = await Assert
            .That(PageCacheKeys.KeyOf(new TermOverviewTarget(new TermOverviewRoute(TermKind.Tag)) { Language = "de" }))
            .IsNotEqualTo(PageCacheKeys.KeyOf(new TermOverviewTarget(new TermOverviewRoute(TermKind.Tag))));
        _ = await Assert
            .That(PageCacheKeys.KeyOf(new ContentTarget(Page(), false) { Language = "de", IsPreview = true }))
            .IsNull();
    }

    [Test]
    public async Task Tags_OfAMultilingualPage_IncludeItsCollection_Only(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var site = new SiteConfiguration("Site", new Uri("https://example.test/"), []);

        var single = PageCacheKeys.TagsOf(new ContentTarget(Page(), false), site);
        var multi = PageCacheKeys.TagsOf(new ContentTarget(Page(), false) { Language = "de" }, site);

        _ = await Assert.That(single).DoesNotContain(PageCacheKeys.Collection("pages"));
        _ = await Assert.That(multi).Contains(PageCacheKeys.Collection("pages"));
        _ = await Assert.That(multi).Contains(PageCacheKeys.Content(Id));
    }
}
