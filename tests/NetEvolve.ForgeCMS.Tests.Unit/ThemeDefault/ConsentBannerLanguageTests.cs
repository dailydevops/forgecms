namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public class ConsentBannerLanguageTests
{
    private static ConsentBannerConfiguration Banner() =>
        new("Datenschutz", "Wir fragen.", "Alle", "Keine", "Einstellungen", "1", 6)
        {
            Translations = new Dictionary<string, ConsentBannerConfiguration>(StringComparer.OrdinalIgnoreCase)
            {
                ["de"] = new("Datenschutz", "Wir fragen.", "Alle", "Keine", "Einstellungen", "1", 6),
                ["en"] = new("Privacy", "We ask.", "Accept all", "Decline all", "Privacy settings", "1", 6),
            },
        };

    private sealed class Provider(SiteConfiguration current) : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } = current;
    }

    private static Task<string> LayoutAsync(string language) =>
        ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout() with { Language = language }, services =>
            services.AddSingleton<ISiteConfigurationProvider>(
                new Provider(
                    new SiteConfiguration(
                        "S",
                        new Uri("https://example.org"),
                        [],
                        null,
                        "de",
                        [],
                        MissingTranslationMode.Fallback,
                        false,
                        Banner()
                    )
                )
            )
        );

    [Test]
    public async Task Layout_UsesTheTextsOfThePageLanguage_InBannerAndFooter()
    {
        var en = await LayoutAsync("en");
        _ = await Assert
            .That(en)
            .Contains(">Privacy<")
            .And.Contains(">Accept all<")
            .And.Contains(">Privacy settings</button>")
            .And.DoesNotContain("Datenschutz")
            .And.DoesNotContain("Einstellungen");

        var de = await LayoutAsync("de");
        _ = await Assert
            .That(de)
            .Contains(">Datenschutz<")
            .And.Contains(">Einstellungen</button>")
            .And.DoesNotContain("Privacy");
    }

    [Test]
    public async Task Layout_UnknownLanguage_UsesTheDefaultTexts()
    {
        var html = await LayoutAsync("fr");

        _ = await Assert.That(html).Contains(">Datenschutz<").And.Contains(">Einstellungen</button>");
    }

    [Test]
    public async Task For_UnknownRegionOfKnownLanguage_UsesThePrimaryLanguage()
    {
        _ = await Assert.That(Banner().For("en-GB").Title).IsEqualTo("Privacy");
        _ = await Assert.That(Banner().For("fr-CA").Title).IsEqualTo("Datenschutz");
        _ = await Assert.That(Banner().For("-x").Title).IsEqualTo("Datenschutz");
    }

    [Test]
    public async Task Footer_WithoutCascade_UsesTheDefaultLanguageBanner()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(Footer),
            new FooterModel("S", ThemeRender.Nav(("Legal", "/legal"))),
            services =>
                services.AddSingleton<ISiteConfigurationProvider>(
                    new Provider(
                        new SiteConfiguration(
                            "S",
                            new Uri("https://example.org"),
                            [],
                            null,
                            "de",
                            [],
                            MissingTranslationMode.Fallback,
                            false,
                            Banner()
                        )
                    )
                )
        );

        _ = await Assert.That(html).Contains(">Einstellungen</button>");
    }
}
