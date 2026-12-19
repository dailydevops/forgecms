namespace NetEvolve.ForgeCMS.Tests.Unit.Localization;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Localization;

public class LanguageAddressesTests
{
    private static readonly SiteConfiguration Multi = new(
        "Site",
        new Uri("https://example.test/"),
        [],
        null,
        "en",
        [new("en"), new("de"), new("pt-BR")],
        MissingTranslationMode.Fallback
    );

    private static readonly SiteConfiguration Single = new("Site", new Uri("https://example.test/"), []);

    [Test]
    [Arguments("/de/about", "de")]
    [Arguments("/de/", "de")]
    [Arguments("/de", "de")]
    [Arguments("/pt-br/x", "pt-BR")]
    public async Task PrefixedLanguage_ExactPrefix_FindsTheLanguage(string address, string tag, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(LanguageAddresses.PrefixedLanguage(Multi, address)?.Tag).IsEqualTo(tag);
    }

    [Test]
    [Arguments("/DE/about")]
    [Arguments("/De/about")]
    [Arguments("/xx/about")]
    [Arguments("/en/about")]
    [Arguments("/dex/about")]
    [Arguments("/d")]
    [Arguments("/")]
    [Arguments("/about/de/x")]
    [Arguments("/pt-BR/x")]
    [Arguments("/%64e/x")]
    public async Task PrefixedLanguage_AnythingElse_HasNoLanguage(string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(LanguageAddresses.PrefixedLanguage(Multi, address)).IsNull();
    }

    [Test]
    public async Task PrefixedLanguage_SingleLanguageSite_NeverHasOne(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(LanguageAddresses.PrefixedLanguage(Single, "/de/about")).IsNull();
    }

    [Test]
    [Arguments("de", "/", "/de/")]
    [Arguments("de", "/about", "/de/about")]
    [Arguments("pt-BR", "/posts/", "/pt-br/posts/")]
    public async Task Prefixed_AddsTheLowerCasePrefix(string tag, string address, string expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(LanguageAddresses.Prefixed(tag, address)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("/de/about", "/about")]
    [Arguments("/de/", "/")]
    [Arguments("/de", "/")]
    [Arguments("/de/docs/guide/", "/docs/guide/")]
    public async Task Unprefixed_RemovesThePrefix(string address, string expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(LanguageAddresses.Unprefixed(Multi.FindLanguage("de")!, address)).IsEqualTo(expected);
    }

    [Test]
    public async Task TagOf_OnlyYieldsConfiguredTags(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(LanguageAddresses.TagOf(Multi, "PT-br")).IsEqualTo("pt-BR");
        _ = await Assert.That(LanguageAddresses.TagOf(Multi, "../../x")).IsEqualTo("en");
        _ = await Assert.That(LanguageAddresses.TagOf(Multi, null)).IsEqualTo("en");
    }
}
