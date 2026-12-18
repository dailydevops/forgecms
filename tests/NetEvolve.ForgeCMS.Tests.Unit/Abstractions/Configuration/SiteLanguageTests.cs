namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Configuration;

using NetEvolve.ForgeCMS.Abstractions.Configuration;

public class SiteLanguageTests
{
    private static readonly Uri Url = new("https://example.org");

    private static CollectionDefinition Collection(string folder = "pages") =>
        new("pages", folder, new UrlPattern("/{path}"), null, "PageLayout");

    private static SiteConfiguration Site(
        string language = "en",
        SiteLanguage[]? languages = null,
        string folder = "pages"
    ) => new("T", Url, [Collection(folder)], null, language, languages ?? [], MissingTranslationMode.Fallback);

    [Test]
    [Arguments("de", "de")]
    [Arguments("en-US", "en-us")]
    [Arguments("zh-Hans-CN", "zh-hans-cn")]
    public async Task Language_PrefixIsTheLowerCaseTag(string tag, string prefix)
    {
        var language = new SiteLanguage(tag);

        _ = await Assert.That(language.Tag).IsEqualTo(tag);
        _ = await Assert.That(language.Prefix).IsEqualTo(prefix);
        _ = await Assert.That(language.Name).IsEqualTo(tag);
    }

    [Test]
    [Arguments("")]
    [Arguments("d")]
    [Arguments("german")]
    [Arguments("de_DE")]
    [Arguments("de/en")]
    [Arguments("de-")]
    [Arguments("../x")]
    public async Task Language_InvalidTag_Throws(string tag) =>
        _ = await Assert.That(() => new SiteLanguage(tag)).Throws<ArgumentException>();

    [Test]
    public async Task Language_NameIsKept_AndValidated()
    {
        _ = await Assert.That(new SiteLanguage("de", "Deutsch").Name).IsEqualTo("Deutsch");
        _ = await Assert.That(() => new SiteLanguage("de", " ")).Throws<ArgumentException>();
        _ = await Assert.That(() => new SiteLanguage("de", "a\nb")).Throws<ArgumentException>();
        _ = await Assert.That(() => new SiteLanguage("de", new string('x', 101))).Throws<ArgumentException>();
    }

    [Test]
    public async Task Language_WithoutName_UsesTheTag_AndNullOrBlankTagThrows()
    {
        _ = await Assert.That(new SiteLanguage("en-US").Name).IsEqualTo("en-US");
        _ = await Assert.That(() => new SiteLanguage(null!)).Throws<ArgumentNullException>();
        _ = await Assert.That(() => new SiteLanguage(" ")).Throws<ArgumentException>();
        _ = await Assert.That(SiteLanguage.IsValidTag(null)).IsFalse();
        _ = await Assert.That(SiteLanguage.IsValidTag("de")).IsTrue();
    }

    [Test]
    public async Task Site_WithoutList_IsSingleLanguage()
    {
        var site = new SiteConfiguration("T", Url, [Collection()]);

        _ = await Assert.That(site.Languages.Count).IsEqualTo(0);
        _ = await Assert.That(site.IsMultilingual).IsFalse();
        _ = await Assert.That(site.MissingTranslation).IsEqualTo(MissingTranslationMode.Fallback);
        _ = await Assert.That(site.FindLanguage("en")).IsNull();
    }

    [Test]
    public async Task Site_WithOneEntry_IsSingleLanguage() =>
        _ = await Assert.That(Site(languages: [new("en")]).IsMultilingual).IsFalse();

    [Test]
    public async Task Site_WithTwoEntries_IsMultilingual_AndFindsLanguagesIgnoringCase()
    {
        var site = Site("EN-us", [new("en-US"), new("de")]);

        _ = await Assert.That(site.IsMultilingual).IsTrue();
        _ = await Assert.That(site.FindLanguage("EN-US")!.Prefix).IsEqualTo("en-us");
        _ = await Assert.That(site.FindLanguage("fr")).IsNull();
    }

    [Test]
    public async Task Site_MissingTranslationMode_IsKept()
    {
        var site = new SiteConfiguration(
            "T",
            Url,
            [Collection()],
            null,
            "en",
            [new("en"), new("de")],
            MissingTranslationMode.NotFound
        );

        _ = await Assert.That(site.MissingTranslation).IsEqualTo(MissingTranslationMode.NotFound);
        _ = await Assert
            .That(() => new SiteConfiguration("T", Url, [Collection()], null, "en", [], (MissingTranslationMode)9))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Site_MoreThan20Languages_Throws()
    {
        var tags = Enumerable.Range(0, 21).Select(i => new SiteLanguage($"x{(char)('a' + i)}")).ToArray();

        _ = await Assert.That(() => Site("xa", tags)).Throws<ArgumentException>();
        _ = await Assert.That(Site("xa", tags[..20]).Languages.Count).IsEqualTo(20);
    }

    [Test]
    public async Task Site_SamePrefixTwice_Throws() =>
        _ = await Assert.That(() => Site("en", [new("en-US"), new("en-us"), new("de")])).Throws<ArgumentException>();

    [Test]
    public async Task Site_ListWithoutTheDefaultLanguage_Throws() =>
        _ = await Assert.That(() => Site("fr", [new("en"), new("de")])).Throws<ArgumentException>();

    [Test]
    [Arguments("de")]
    [Arguments("DE/news")]
    public async Task Site_CollectionFolderStartingWithAPrefix_Throws(string folder) =>
        _ = await Assert.That(() => Site("en", [new("en"), new("de")], folder)).Throws<ArgumentException>();

    [Test]
    public async Task Site_CollectionFolderThatOnlyStartsWithTheLettersOfAPrefix_IsFine() =>
        _ = await Assert.That(Site("en", [new("en"), new("de")], "design").Collections.Count).IsEqualTo(1);
}
