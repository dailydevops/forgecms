namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public partial class ConsentBannerTests
{
    private const string Xss = "\"><script>alert(1)</script>&'";

    [GeneratedRegex(@"<script(?![^>]*\ssrc=""/)[^>]*>|<script[^>]*>[^<]", RegexOptions.IgnoreCase)]
    private static partial Regex InlineScript();

    [GeneratedRegex(@"\son[a-z]+\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex EventHandler();

    private static ConsentBannerConfiguration Banner(string text = "We ask first.", string version = "1") =>
        new("Privacy", text, "Accept all", "Decline all", "Privacy settings", version, 6);

    private static SiteConfiguration Site(ConsentBannerConfiguration? banner) =>
        new(
            "Sample Site",
            new Uri("https://example.org"),
            [],
            null,
            "en",
            [],
            MissingTranslationMode.Fallback,
            false,
            banner
        );

    private static Task<string> LayoutAsync(ConsentBannerConfiguration? banner) =>
        ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout(), services =>
            services.AddSingleton<ISiteConfigurationProvider>(new Provider(Site(banner)))
        );

    private sealed class Provider(SiteConfiguration current) : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } = current;
    }

    [Test]
    public async Task Off_RendersTheLayoutExactlyAsWithoutAProvider()
    {
        var plain = await ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout());

        _ = await Assert.That(await LayoutAsync(null)).IsEqualTo(plain);
        _ = await Assert.That(plain).DoesNotContain("consent", StringComparison.OrdinalIgnoreCase);
    }

    [Test]
    public async Task Off_FooterRendersNoSettingsButton()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(Footer),
            new FooterModel("Sample Site", ThemeRender.Nav(("Legal", "/legal"))),
            services => services.AddSingleton<ISiteConfigurationProvider>(new Provider(Site(null)))
        );

        _ = await Assert.That(html).DoesNotContain("consent", StringComparison.OrdinalIgnoreCase);
    }

    [Test]
    public async Task On_RendersRegionWithBothButtonsAndTheScript()
    {
        var html = await LayoutAsync(Banner());

        _ = await Assert
            .That(html)
            .Contains("role=\"region\"")
            .And.Contains("aria-labelledby=\"forge-consent-title\"")
            .And.Contains("id=\"forge-consent-title\">Privacy<")
            .And.Contains("We ask first.")
            .And.Contains("data-forge-consent-accept")
            .And.Contains(">Accept all<")
            .And.Contains("data-forge-consent-decline")
            .And.Contains(">Decline all<")
            .And.Contains("data-version=\"1\"")
            .And.Contains("data-months=\"6\"")
            .And.Contains("<script src=\"/_content/NetEvolve.ForgeCMS.Theme.Default/consent.js\" defer></script>");
        // Without script no banner appears: it starts hidden.
        _ = await Assert.That(Regex.IsMatch(html, @"<section[^>]*data-forge-consent[^>]*\shidden")).IsTrue();
    }

    [Test]
    public async Task On_DeclineIsAsPresentAsAccept()
    {
        var html = await LayoutAsync(Banner());
        var accept = Regex.Match(html, @"<button[^>]*data-forge-consent-accept[^>]*>").Value;
        var decline = Regex.Match(html, @"<button[^>]*data-forge-consent-decline[^>]*>").Value;

        _ = await Assert.That(accept).IsNotEmpty();
        _ = await Assert
            .That(accept.Replace("accept", "x", StringComparison.Ordinal))
            .IsEqualTo(decline.Replace("decline", "x", StringComparison.Ordinal));
    }

    [Test]
    public async Task On_FooterHasHiddenSettingsButtonWithTheLabel()
    {
        var html = await LayoutAsync(Banner());

        _ = await Assert
            .That(
                Regex.IsMatch(
                    html,
                    @"<footer.*<button[^>]*data-forge-consent-open[^>]*\shidden[^>]*>Privacy settings</button>.*</footer>",
                    RegexOptions.Singleline
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task On_FooterSlotAlone_AlsoHasTheSettingsButton()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(Footer),
            new FooterModel("Sample Site", ThemeRender.Nav(("Legal", "/legal"))),
            services => services.AddSingleton<ISiteConfigurationProvider>(new Provider(Site(Banner())))
        );

        _ = await Assert.That(html).Contains("data-forge-consent-open").And.Contains("Privacy settings");
    }

    [Test]
    public async Task On_HostileConfiguredTexts_AreEncoded()
    {
        var banner = new ConsentBannerConfiguration(Xss, Xss, Xss, Xss, Xss, Xss, 6);
        var html = await LayoutAsync(banner);

        _ = await Assert.That(html).DoesNotContain("<script>alert").And.DoesNotContain("\"><script");
        _ = await Assert.That(InlineScript().IsMatch(html)).IsFalse();
        _ = await Assert.That(EventHandler().IsMatch(html)).IsFalse();
        _ = await Assert.That(html).Contains("&lt;script&gt;alert(1)");
        _ = await Assert.That(html).Contains("data-version=\"&quot;&gt;&lt;script&gt;");
    }

    [Test]
    public async Task On_HasNoInlineStyleHandlerOrExternalUrl()
    {
        var html = await LayoutAsync(Banner());

        _ = await Assert.That(InlineScript().IsMatch(html)).IsFalse();
        _ = await Assert.That(EventHandler().IsMatch(html)).IsFalse();
        _ = await Assert.That(html).DoesNotContain(" style=").And.DoesNotContain("javascript:");
        _ = await Assert.That(html).DoesNotContain("http://").And.DoesNotContain("https://");
    }

    [Test]
    public async Task ConsentScript_StoresOnlyInLocalStorageAndIsDefensive(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var js = await File.ReadAllTextAsync(
            Path.Combine(ThemeRender.ProjectDirectory, "wwwroot", "consent.js"),
            cancellationToken
        );

        _ = await Assert
            .That(js)
            .Contains("localStorage")
            .And.Contains("\"forgecms-consent\"")
            .And.Contains("try")
            .And.Contains("catch")
            .And.DoesNotContain("document.cookie")
            .And.DoesNotContain("XMLHttpRequest")
            .And.DoesNotContain("fetch(")
            .And.DoesNotContain("sendBeacon");
    }
}
