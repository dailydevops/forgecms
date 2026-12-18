namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Configuration;

using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.FlatFile.Configuration;

public class SiteConfigurationLoaderLanguageTests
{
    // The site block takes the lines 1 to 3, the default language line 4, the language settings start on line 5.
    private const string Site = "site:\n  title: T\n  baseUrl: https://example.org\n  language: en\n";
    private const string Collection =
        "collections:\n  - name: pages\n    folder: pages\n    urlPattern: /{path}\n    defaultSlot: PageLayout\n";

    private static SiteConfigurationLoader Loader(string yaml, ReservedPrefixSet? reserved = null)
    {
        var dir = Directory.CreateTempSubdirectory("forgecms-test").FullName;
        File.WriteAllText(Path.Combine(dir, "forgecms.yaml"), yaml);
        return new(dir, NullLogger<SiteConfigurationLoader>.Instance, reserved);
    }

    public static IEnumerable<Func<(string Yaml, int Line)>> Invalid()
    {
        yield return () => (Site + "  languages: en\n", 5); // not a list
        yield return () => (Site + "  languages: []\n", 5); // empty list
        yield return () => (Site + "  languages:\n    - en\n    - de_DE\n", 7); // invalid tag
        yield return () => (Site + "  languages:\n    - en\n    - toolong\n", 7);
        yield return () => (Site + "  languages:\n    - en\n    - { code: 'x y', name: X }\n", 7);
        yield return () => (Site + "  languages:\n    - en\n    - [de]\n", 7); // neither tag nor mapping
        yield return () => (Site + "  languages:\n    - en\n    - { name: Deutsch }\n", 7); // code missing
        yield return () => (Site + "  languages:\n    - en\n    - { code: de, name: '' }\n", 7); // invalid name
        yield return () => (Site + "  languages:\n    - en\n    - { code: de, extra: 1 }\n", 7); // unknown key
        yield return () => (Site + "  languages:\n    - en\n    - de\n    - DE\n", 8); // duplicate prefix
        yield return () => (Site + "  languages:\n    - en\n    - pt-BR\n    - PT-br\n", 8);
        yield return () => (Site + "  languages:\n    - de\n    - fr\n", 6); // default language not in the list
        yield return () => (Site + "  languages: [en, de]\n  missingTranslation: maybe\n", 6); // bad mode
        yield return () => (Site + "  languages: [en, de]\n  missingTranslation: [a]\n", 6);
        yield return () => (Site + "  missingTranslation: notFound\n", 5); // no languages at all
        yield return () => (Site + "  languages: [en]\n  missingTranslation: fallback\n", 6); // one entry only
        yield return () =>
            (
                Site
                    + "  languages: [en, de]\n"
                    + Collection.Replace("folder: pages", "folder: de/pages", StringComparison.Ordinal),
                7
            );
        yield return () =>
            (
                Site
                    + "  languages: [en, de]\n"
                    + Collection.Replace("folder: pages", "folder: DE", StringComparison.Ordinal),
                7
            );
        yield return () =>
            (
                Site
                    + "  languages: [en, de]\n"
                    + Collection.Replace("folder: pages", "folder: pt", StringComparison.Ordinal),
                -1
            );
    }

    [Test]
    [MethodDataSource(nameof(Invalid))]
    public async Task Load_InvalidLanguages_ThrowsWithFileAndLine(string yaml, int line)
    {
        if (line < 0)
        {
            // Valid: the folder does not start with the prefix of a configured language.
            var ok = Loader(yaml);
            ok.Load();
            _ = await Assert.That(ok.Current.Languages.Count).IsEqualTo(2);
            return;
        }

        var ex = await Assert.That(Loader(yaml).Load).Throws<SiteConfigurationException>();

        _ = await Assert.That(ex!.FilePath).EndsWith("forgecms.yaml");
        _ = await Assert.That(ex.Line).IsEqualTo(line);
    }

    [Test]
    public async Task Load_MoreThanTwentyLanguages_ThrowsAtTheList()
    {
        var tags = string.Concat(Enumerable.Range(0, 21).Select(i => $"    - a{(char)('a' + i)}\n"));

        var ex = await Assert.That(Loader(Site + "  languages:\n" + tags).Load).Throws<SiteConfigurationException>();

        _ = await Assert.That(ex!.Line).IsEqualTo(6);
        _ = await Assert.That(ex.Message).Contains("more than 20");
    }

    [Test]
    public async Task Load_TwentyLanguages_Work()
    {
        var tags = "    - en\n" + string.Concat(Enumerable.Range(0, 19).Select(i => $"    - a{(char)('a' + i)}\n"));
        var loader = Loader(Site + "  languages:\n" + tags);

        loader.Load();

        _ = await Assert.That(loader.Current.Languages.Count).IsEqualTo(20);
    }

    [Test]
    public async Task Load_LanguagePrefixThatIsReserved_ThrowsAtTheEntry()
    {
        var yaml = Site + "  languages:\n    - en\n    - api\n";

        var ex = await Assert
            .That(Loader(yaml, new ReservedPrefixSet(["/API"])).Load)
            .Throws<SiteConfigurationException>();

        _ = await Assert.That(ex!.Line).IsEqualTo(7);
        _ = await Assert.That(ex.Message).Contains("reserved");
    }

    [Test]
    public async Task Load_LanguagePrefixThatIsNotReserved_Works()
    {
        var loader = Loader(Site + "  languages:\n    - en\n    - api\n", new ReservedPrefixSet(["/other"]));

        loader.Load();

        _ = await Assert.That(loader.Current.Languages.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Load_ReservedTagOfTheDefaultLanguage_Works()
    {
        // The default language has no prefix, so a host prefix equal to its tag is no conflict.
        var yaml = "site:\n  title: T\n  baseUrl: https://example.org\n  language: api\n  languages: [api, de]\n";
        var loader = Loader(yaml, new ReservedPrefixSet(["/api"]));

        loader.Load();

        _ = await Assert.That(loader.Current.Language).IsEqualTo("api");
    }

    [Test]
    public async Task Load_LanguagesWithNamesAndMode_AreRead()
    {
        var loader = Loader(
            Site
                + "  languages:\n    - en\n    - { code: de, name: Deutsch }\n    - pt-BR\n  missingTranslation: notFound\n"
        );

        loader.Load();

        var configuration = loader.Current;
        _ = await Assert.That(configuration.IsMultilingual).IsTrue();
        _ = await Assert.That(configuration.Languages.Select(l => l.Tag)).IsEquivalentTo(["en", "de", "pt-BR"]);
        _ = await Assert.That(configuration.Languages[1].Name).IsEqualTo("Deutsch");
        _ = await Assert.That(configuration.Languages[2].Prefix).IsEqualTo("pt-br");
        _ = await Assert.That(configuration.MissingTranslation).IsEqualTo(MissingTranslationMode.NotFound);
    }

    [Test]
    [Arguments("fallback")]
    [Arguments("FALLBACK")]
    public async Task Load_FallbackMode_IsCaseInsensitive(string mode)
    {
        var loader = Loader(Site + $"  languages: [en, de]\n  missingTranslation: {mode}\n");

        loader.Load();

        _ = await Assert.That(loader.Current.MissingTranslation).IsEqualTo(MissingTranslationMode.Fallback);
    }

    [Test]
    public async Task Load_ModeOmitted_IsFallback()
    {
        var loader = Loader(Site + "  languages: [en, de]\n");

        loader.Load();

        _ = await Assert.That(loader.Current.MissingTranslation).IsEqualTo(MissingTranslationMode.Fallback);
    }

    [Test]
    public async Task Load_SingleEntryOrNoList_IsSingleLanguage()
    {
        var one = Loader(Site + "  languages: [en]\n");
        var none = Loader(Site);

        one.Load();
        none.Load();

        _ = await Assert.That(one.Current.IsMultilingual).IsFalse();
        _ = await Assert.That(none.Current.IsMultilingual).IsFalse();
        _ = await Assert.That(none.Current.Languages.Count).IsEqualTo(0);
    }
}
