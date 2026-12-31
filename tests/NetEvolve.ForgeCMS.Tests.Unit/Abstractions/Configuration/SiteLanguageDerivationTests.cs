namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Configuration;

using NetEvolve.ForgeCMS.Abstractions.Configuration;

public class SiteLanguageDerivationTests
{
    private static SiteConfiguration Site(params string[] languages) =>
        new(
            "T",
            new Uri("https://example.org/"),
            [
                new CollectionDefinition("docs", "docs", new UrlPattern("/docs/{path}"), null, "index"),
                new CollectionDefinition("deep", "docs/deep", new UrlPattern("/deep/{path}"), null, "index"),
            ],
            null,
            languages.Length == 0 ? "en" : languages[0],
            [.. languages.Select(l => new SiteLanguage(l))],
            MissingTranslationMode.Fallback
        );

    [Test]
    [Arguments("docs/a.md", "de")]
    [Arguments("docs/a.en.md", "en")]
    [Arguments("docs/a.EN.md", "en")]
    [Arguments("en/docs/b.md", "en")]
    [Arguments("EN/docs/b.md", "en")]
    [Arguments("de/docs/c.md", "de")]
    [Arguments("en/docs/c.en.md", "en")]
    [Arguments("docs/d.fr.md", "de")]
    [Arguments("docs/.en.md", "de")]
    [Arguments("docs/a.b.en.md", "en")]
    [Arguments("docs/deep/x.en.md", "en")]
    [Arguments("de/docs/deep/x.md", "de")]
    [Arguments("docs/a.en.txt", "de")]
    public async Task LanguageOf_WithSeveralLanguages_FollowsFolderAndSuffix(
        string path,
        string expected,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert.That(SiteLanguageDerivation.LanguageOf(Site("de", "en"), path)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("de/docs/a.en.md")]
    [Arguments("en/docs/a.de.md")]
    [Arguments("other/a.md")]
    [Arguments("fr/docs/a.md")]
    [Arguments("en/other/a.md")]
    [Arguments("docs")]
    public async Task LanguageOf_ForAnIgnoredFileOrOutsideEveryCollection_IsNull(
        string path,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert.That(SiteLanguageDerivation.LanguageOf(Site("de", "en"), path)).IsNull();
    }

    [Test]
    public async Task LanguageOf_WithoutConfigurationOrWithASingleLanguage_IsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert.That(SiteLanguageDerivation.LanguageOf(null, "docs/a.md")).IsNull();
        _ = await Assert.That(SiteLanguageDerivation.LanguageOf(Site(), "docs/a.en.md")).IsNull();
        _ = await Assert.That(SiteLanguageDerivation.LanguageOf(Site("de"), "docs/a.de.md")).IsNull();
    }

    [Test]
    public async Task CollectionOf_TakesTheLongestFolder_AlsoThroughALanguageFolder(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var site = Site("de", "en");

        _ = await Assert
            .That(SiteLanguageDerivation.CollectionOf(site, site.Collections, "docs/deep/x.md")!.Name)
            .IsEqualTo("deep");
        _ = await Assert
            .That(SiteLanguageDerivation.CollectionOf(site, site.Collections, "en/docs/x.md")!.Name)
            .IsEqualTo("docs");
        _ = await Assert.That(SiteLanguageDerivation.CollectionOf(site, site.Collections, "fr/docs/x.md")).IsNull();
    }

    [Test]
    public async Task Locate_ReportsTheNeutralPathAndAnUnknownSuffix(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var site = Site("de", "en");
        var docs = site.Collections[0];

        var known = SiteLanguageDerivation.Locate(site, docs, "en/docs/a.en.md");
        var unknown = SiteLanguageDerivation.Locate(site, docs, "docs/a.fr.md");
        var clash = SiteLanguageDerivation.Locate(site, docs, "de/docs/a.en.md");

        _ = await Assert.That(known.Neutral).IsEqualTo("docs/a.md");
        _ = await Assert.That(known.Language!.Tag).IsEqualTo("en");
        _ = await Assert.That(unknown.UnknownSuffix).IsEqualTo("fr");
        _ = await Assert.That(unknown.Neutral).IsEqualTo("docs/a.fr.md");
        _ = await Assert.That(clash.Ignored).IsTrue();
        _ = await Assert.That(clash.Language).IsNull();
    }
}
