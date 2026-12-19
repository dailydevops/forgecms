namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public class LanguageThemeTests
{
    private static readonly LanguageSwitcherModel Switcher = new([
        new LanguageLink("en", "English", new Uri("/about", UriKind.Relative), false),
        new LanguageLink("de", "Deutsch", new Uri("/de/about", UriKind.Relative), true),
        new LanguageLink("pt-BR", "Português", new Uri("/pt-br/about", UriKind.Relative), false),
    ]);

    private static SiteLayoutModel Multilingual() =>
        ThemeRender.Layout() with
        {
            Language = "de",
            Head = new HeadModel
            {
                CanonicalUrl = new Uri("https://example.test/de/about"),
                Alternates =
                [
                    new AlternateLink("en", new Uri("https://example.test/about")),
                    new AlternateLink("de", new Uri("https://example.test/de/about")),
                    new AlternateLink("x-default", new Uri("https://example.test/about")),
                ],
            },
            LanguageSwitcher = Switcher,
        };

    [Test]
    public async Task LanguageSwitcher_MatchesSnapshot() =>
        _ = await Verify(await ThemeRender.SlotAsync(typeof(LanguageSwitcher), Switcher), "html");

    [Test]
    public async Task SiteLayout_Multilingual_MatchesSnapshot() =>
        _ = await Verify(await ThemeRender.SlotAsync(typeof(SiteLayout), Multilingual()), "html");

    [Test]
    public async Task SiteLayout_WithoutLanguageData_HasNoCanonicalAlternatesOrSwitcher(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout());

        _ = await Assert.That(html).DoesNotContain("canonical");
        _ = await Assert.That(html).DoesNotContain("hreflang");
        _ = await Assert.That(html).DoesNotContain("forge-language-switcher");
    }

    [Test]
    public async Task LanguageSwitcher_WithOneLanguage_RendersNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var one = new LanguageSwitcherModel([new LanguageLink("en", "English", new Uri("/a", UriKind.Relative), true)]);

        _ = await Assert.That(await ThemeRender.SlotAsync(typeof(LanguageSwitcher), one)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Links_WithUnsafeAddressesOrHostileNames_AreNeverLinkedOrReflectedUnencoded(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var hostile = Multilingual() with
        {
            Head = new HeadModel
            {
                CanonicalUrl = new Uri("javascript:alert(1)"),
                Alternates = [new AlternateLink("de\"><script>x</script>", new Uri("ftp://example.test/x"))],
            },
            LanguageSwitcher = new LanguageSwitcherModel([
                new LanguageLink("de", "<script>x</script>", new Uri("javascript:alert(1)"), false),
                new LanguageLink("en", "English", new Uri("//evil.test/x", UriKind.RelativeOrAbsolute), false),
            ]),
        };

        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), hostile);

        _ = await Assert.That(html).DoesNotContain("javascript:");
        _ = await Assert.That(html).DoesNotContain("<script>x</script>");
        _ = await Assert.That(html).DoesNotContain("rel=\"canonical\"");
        _ = await Assert.That(html).DoesNotContain("rel=\"alternate\"");
        _ = await Assert.That(html).DoesNotContain("evil.test");
    }
}
