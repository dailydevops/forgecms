namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Configuration;

using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Configuration;

/// <summary>The <c>consent:</c> section with keys and the operator's text files per language.</summary>
public class SiteConfigurationLoaderConsentTextsTests
{
    private const string Site =
        "site:\n  title: T\n  baseUrl: https://example.org\n  language: de\n  languages: [de, en]\n";
    private const string Keys =
        "consent:\n  titleKey: t\n  textKey: x\n  acceptLabelKey: a\n  declineLabelKey: d\n  settingsLabelKey: s\n  version: v3\n";

    private static string Texts(string prefix) =>
        $"t: {prefix} title\nx: {prefix} text\na: {prefix} accept\nd: {prefix} decline\ns: {prefix} settings\n";

    private static (SiteConfigurationLoader Loader, string Dir) Loader(
        string yaml,
        params (string Language, string Content)[] files
    )
    {
        var dir = Directory.CreateTempSubdirectory("forgecms-test").FullName;
        File.WriteAllText(Path.Combine(dir, "forgecms.yaml"), yaml);
        _ = Directory.CreateDirectory(Path.Combine(dir, "texts"));
        foreach (var (language, content) in files)
        {
            File.WriteAllText(Path.Combine(dir, "texts", $"consent.{language}.yaml"), content);
        }

        return (new(dir, NullLogger<SiteConfigurationLoader>.Instance), dir);
    }

    [Test]
    public async Task Load_Keys_ResolvePerLanguage()
    {
        var (loader, _) = Loader(Site + Keys, ("de", Texts("de")), ("en", Texts("en")));
        loader.Load();

        var banner = loader.Current.ConsentBanner!;
        _ = await Assert.That(banner.Title).IsEqualTo("de title");
        _ = await Assert.That(banner.TextVersion).IsEqualTo("v3");
        _ = await Assert.That(banner.For("en").Title).IsEqualTo("en title");
        _ = await Assert.That(banner.For("en-US").SettingsLabel).IsEqualTo("en settings");
        _ = await Assert.That(banner.For("de").AcceptLabel).IsEqualTo("de accept");
        _ = await Assert.That(banner.For("en").TextVersion).IsEqualTo("v3");
    }

    [Test]
    public async Task Load_MissingLanguageFile_FallsBackToDefaultLanguage()
    {
        var (loader, _) = Loader(Site + Keys, ("de", Texts("de")));
        loader.Load();

        _ = await Assert.That(loader.Current.ConsentBanner!.For("en").Title).IsEqualTo("de title");
    }

    [Test]
    public async Task Load_MissingKeyInLanguage_FallsBackPerKey()
    {
        var (loader, _) = Loader(Site + Keys, ("de", Texts("de")), ("en", "t: en title\nx: en text\n"));
        loader.Load();

        var en = loader.Current.ConsentBanner!.For("en");
        _ = await Assert.That(en.Title).IsEqualTo("en title");
        _ = await Assert.That(en.AcceptLabel).IsEqualTo("de accept");
    }

    [Test]
    public async Task Load_UnknownLanguage_GivesDefaultTexts()
    {
        var (loader, _) = Loader(Site + Keys, ("de", Texts("de")), ("en", Texts("en")));
        loader.Load();

        _ = await Assert.That(loader.Current.ConsentBanner!.For("fr").Title).IsEqualTo("de title");
    }

    [Test]
    public async Task Load_DefaultFileMissing_NamesTheFile()
    {
        var (loader, dir) = Loader(Site + Keys, ("en", Texts("en")));

        var ex = Assert.Throws<SiteConfigurationException>(loader.Load);
        _ = await Assert.That(ex.FilePath).IsEqualTo(Path.Combine(dir, "texts", "consent.de.yaml"));
    }

    [Test]
    public async Task Load_KeyMissingInDefaultFile_NamesFileAndPosition()
    {
        var (loader, dir) = Loader(Site + Keys, ("de", "t: a\nx: b\na: c\nd: d\n"));

        var ex = Assert.Throws<SiteConfigurationException>(loader.Load);
        _ = await Assert.That(ex.FilePath).IsEqualTo(Path.Combine(dir, "texts", "consent.de.yaml"));
        _ = await Assert.That(ex.Line).IsEqualTo(1);
        _ = await Assert.That(ex.Message).Contains("'s'").And.Contains("settingsLabelKey");
    }

    [Test]
    public async Task Load_TooLongTextInOtherLanguage_NamesThatFileAndLine()
    {
        var (loader, dir) = Loader(
            Site + Keys,
            ("de", Texts("de")),
            ("en", "t: en\nx: en\na: " + new string('a', 51) + "\nd: d\ns: s\n")
        );

        var ex = Assert.Throws<SiteConfigurationException>(loader.Load);
        _ = await Assert.That(ex.FilePath).IsEqualTo(Path.Combine(dir, "texts", "consent.en.yaml"));
        _ = await Assert.That(ex.Line).IsEqualTo(3);
    }

    [Test]
    public async Task Load_InvalidYamlInTextFile_NamesFileAndPosition()
    {
        var (loader, dir) = Loader(Site + Keys, ("de", "t: [\n"));

        var ex = Assert.Throws<SiteConfigurationException>(loader.Load);
        _ = await Assert.That(ex.FilePath).IsEqualTo(Path.Combine(dir, "texts", "consent.de.yaml"));
        _ = await Assert.That(ex.Line).IsGreaterThan(0);
    }

    [Test]
    public async Task Load_MixingTextsAndKeys_IsAnError()
    {
        var (loader, _) = Loader(Site + Keys + "  title: Privacy\n", ("de", Texts("de")));

        var ex = Assert.Throws<SiteConfigurationException>(loader.Load);
        _ = await Assert.That(ex.Message).Contains("either");
    }

    [Test]
    public async Task Load_SingleLanguageSiteWithKeys_UsesTheSiteLanguageFile()
    {
        var (loader, _) = Loader("site:\n  title: T\n  baseUrl: https://example.org\n" + Keys, ("en", Texts("en")));
        loader.Load();

        _ = await Assert.That(loader.Current.ConsentBanner!.Title).IsEqualTo("en title");
    }

    [Test]
    public async Task Load_FlatTexts_StayValidWithoutAnyTextFile()
    {
        var (loader, _) = Loader(
            Site
                + "consent:\n  title: Privacy\n  text: We ask.\n  acceptLabel: A\n  declineLabel: D\n  settingsLabel: S\n"
        );
        loader.Load();

        var banner = loader.Current.ConsentBanner!;
        _ = await Assert.That(banner.For("en")).IsSameReferenceAs(banner);
        _ = await Assert.That(banner.Title).IsEqualTo("Privacy");
    }

    [Test]
    public async Task Load_NonScalarValueInTextFile_NamesFileAndLine()
    {
        var (loader, dir) = Loader(Site + Keys, ("de", "t: [a]\n"));

        var ex = Assert.Throws<SiteConfigurationException>(loader.Load);
        _ = await Assert.That(ex.FilePath).IsEqualTo(Path.Combine(dir, "texts", "consent.de.yaml"));
        _ = await Assert.That(ex.Message).Contains("scalar");
    }

    [Test]
    public async Task Load_DuplicateKeyInTextFile_IsAnError()
    {
        var (loader, _) = Loader(Site + Keys, ("de", "t: a\nt: b\n"));

        var ex = Assert.Throws<SiteConfigurationException>(loader.Load);
        _ = await Assert.That(ex.Message).Contains("t");
    }

    [Test]
    public async Task Load_TextFileRootNotAMapping_IsAnError()
    {
        var (loader, dir) = Loader(Site + Keys, ("de", "- a\n- b\n"));

        var ex = Assert.Throws<SiteConfigurationException>(loader.Load);
        _ = await Assert.That(ex.FilePath).IsEqualTo(Path.Combine(dir, "texts", "consent.de.yaml"));
        _ = await Assert.That(ex.Message).Contains("mapping");
    }

    [Test]
    public async Task Load_EmptyTextFile_IsAnError()
    {
        var (loader, _) = Loader(Site + Keys, ("de", ""));

        var ex = Assert.Throws<SiteConfigurationException>(loader.Load);
        _ = await Assert.That(ex.Message).Contains("mapping");
    }

    [Test]
    public async Task Load_InvalidMonthsWithKeys_IsAnError()
    {
        var (loader, _) = Loader(Site + Keys + "  months: 99\n", ("de", Texts("de")));

        var ex = Assert.Throws<SiteConfigurationException>(loader.Load);
        _ = await Assert.That(ex.Message).Contains("consent.months");
    }

    [Test]
    public async Task Load_ValidMonthsWithKeys_AreKept()
    {
        var (loader, _) = Loader(Site + Keys + "  months: 3\n", ("de", Texts("de")));
        loader.Load();

        _ = await Assert.That(loader.Current.ConsentBanner!.For("en").ValidityMonths).IsEqualTo(3);
    }

    [Test]
    public async Task Load_EmptyTextWithKeys_NamesTheKeyAndFile()
    {
        var (loader, dir) = Loader(Site + Keys, ("de", "t: ''\nx: b\na: c\nd: d\ns: e\n"));

        var ex = Assert.Throws<SiteConfigurationException>(loader.Load);
        _ = await Assert.That(ex.FilePath).IsEqualTo(Path.Combine(dir, "texts", "consent.de.yaml"));
        _ = await Assert.That(ex.Line).IsEqualTo(1);
    }

    [Test]
    public async Task Load_TooLongVersionWithKeys_IsAnError()
    {
        var (loader, _) = Loader(
            Site + Keys.Replace("version: v3", "version: " + new string('v', 200), StringComparison.Ordinal),
            ("de", Texts("de"))
        );

        var ex = Assert.Throws<SiteConfigurationException>(loader.Load);
        _ = await Assert.That(ex.Message).Contains("consent.version");
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("  ")]
    public async Task For_BlankLanguage_ReturnsTheBannerItself(string? language)
    {
        var banner = new ConsentBannerConfiguration("T", "X", "A", "D", "S", "1", 6);

        _ = await Assert.That(banner.For(language)).IsSameReferenceAs(banner);
    }
}
