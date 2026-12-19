namespace NetEvolve.ForgeCMS.Tests.Unit.Authors;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Authors;
using NetEvolve.ForgeCMS.Caching;

public class AuthorCacheAndUrlTests
{
    private static readonly SiteConfiguration Single = new("Site", new Uri("https://example.test/"), []);

    private static readonly SiteConfiguration Multi = new(
        "Site",
        new Uri("https://example.test/"),
        [],
        null,
        "en",
        [new SiteLanguage("en"), new SiteLanguage("de", "Deutsch")],
        MissingTranslationMode.Fallback
    );

    [Test]
    public async Task CacheKeys_ComeFromTheConfirmedRoute_AndCarryTheAuthorsTag()
    {
        var one = new AuthorTarget(new AuthorRoute("jane", "Jane"), 1);
        var sameIdOtherName = new AuthorTarget(new AuthorRoute("jane", "Other"), 1);
        var second = new AuthorTarget(new AuthorRoute("jane", "Jane"), 2);
        var german = new AuthorTarget(new AuthorRoute("jane", "Jane") { Language = "de" }, 1);
        var overview = new AuthorOverviewTarget(new AuthorOverviewRoute());
        var germanOverview = new AuthorOverviewTarget(new AuthorOverviewRoute { Language = "de" });

        var keys = new[] { one, second, german }
            .Select(t => PageCacheKeys.KeyOf(t))
            .Append(PageCacheKeys.KeyOf(overview))
            .Append(PageCacheKeys.KeyOf(germanOverview))
            .ToList();

        _ = await Assert.That(PageCacheKeys.KeyOf(one)).IsEqualTo(PageCacheKeys.KeyOf(sameIdOtherName));
        _ = await Assert.That(keys.Distinct().Count()).IsEqualTo(5);
        _ = await Assert
            .That(keys.All(k => k is not null && k.StartsWith("forge:page:", StringComparison.Ordinal)))
            .IsTrue();
        _ = await Assert
            .That(PageCacheKeys.TagsOf(one, Single))
            .Contains(PageCacheKeys.Authors)
            .And.Contains(PageCacheKeys.All);
        _ = await Assert.That(PageCacheKeys.TagsOf(overview, Single)).Contains(PageCacheKeys.Authors);
    }

    [Test]
    public async Task Prefix_IsEmptyForTheDefaultLanguageAndASingleLanguageSite_AndTheLanguagePrefixOtherwise()
    {
        _ = await Assert.That(AuthorUrls.Prefix(Single, null)).IsEqualTo(string.Empty);
        _ = await Assert.That(AuthorUrls.Prefix(Single, "de")).IsEqualTo(string.Empty);
        _ = await Assert.That(AuthorUrls.Prefix(Multi, "en")).IsEqualTo(string.Empty);
        _ = await Assert.That(AuthorUrls.Prefix(Multi, null)).IsEqualTo(string.Empty);
        _ = await Assert.That(AuthorUrls.Prefix(Multi, "de")).IsEqualTo("/de");
        _ = await Assert.That(AuthorUrls.Prefix(Multi, "fr")).IsEqualTo(string.Empty);
    }
}
