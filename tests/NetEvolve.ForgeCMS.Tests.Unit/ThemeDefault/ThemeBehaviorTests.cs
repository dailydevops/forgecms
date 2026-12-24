namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

public partial class ThemeBehaviorTests
{
    [Test]
    [Arguments(ColorModes.Light)]
    [Arguments(ColorModes.Dark)]
    [Arguments(ColorModes.None)]
    public async Task ThemeToggle_SingleMode_RendersNoToggle(ColorModes modes) =>
        _ = await Assert
            .That(await ThemeRender.SlotAsync(typeof(ThemeToggle), new ThemeToggleModel(modes)))
            .IsEqualTo(string.Empty);

    [Test]
    public async Task ThemeToggle_Both_RendersHiddenButton()
    {
        var html = await ThemeRender.SlotAsync(typeof(ThemeToggle), new ThemeToggleModel(ColorModes.Both));

        _ = await Assert.That(html).Contains("<button").And.Contains("data-forge-theme-toggle").And.Contains("hidden");
    }

    [Test]
    public async Task ThemeToggle_Both_NameContainsVisibleLabelAndExposesState()
    {
        var html = await ThemeRender.SlotAsync(typeof(ThemeToggle), new ThemeToggleModel(ColorModes.Both));

        // WCAG 2.5.3: no aria-label that could override the visible text; WCAG 4.1.2: state is exposed.
        _ = await Assert
            .That(html)
            .DoesNotContain("aria-label")
            .And.Contains(">Theme</button>")
            .And.Contains("aria-pressed=\"false\"");
    }

    [Test]
    public async Task ThemeScript_UpdatesPressedStateOnLoadAndClick(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var script = await File.ReadAllTextAsync(
            Path.Combine(ThemeRender.ProjectDirectory, "wwwroot", "theme.js"),
            cancellationToken
        );

        _ = await Assert.That(script).Contains("function sync(").And.Contains("\"aria-pressed\"");
        // sync runs once on load and once after each click.
        _ = await Assert.That(script.Split("sync(").Length - 1).IsEqualTo(3);
    }

    [Test]
    public async Task Header_Both_ContainsToggle() =>
        _ = await Assert
            .That(await ThemeRender.SlotAsync(typeof(Header), new HeaderModel("S", ThemeRender.Nav())))
            .Contains("data-forge-theme-toggle");

    [Test]
    [Arguments(ColorModes.Light)]
    [Arguments(ColorModes.Dark)]
    public async Task Header_SingleMode_HasNoToggle(ColorModes modes)
    {
        var html = await ThemeRender.ComponentAsync<DefaultHeader>(
            new() { ["Model"] = new HeaderModel("S", ThemeRender.Nav()), ["Modes"] = modes }
        );

        _ = await Assert.That(html).DoesNotContain("data-forge-theme-toggle");
    }

    [Test]
    public async Task SiteLayout_Both_LoadsThemeScriptInHeadWithoutFixedMode()
    {
        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout());

        _ = await Assert
            .That(html)
            .Contains("<script src=\"/_content/NetEvolve.ForgeCMS.Theme.Default/theme.js\"></script>");
        _ = await Assert
            .That(html.IndexOf("theme.js", StringComparison.Ordinal))
            .IsLessThan(html.IndexOf("</head>", StringComparison.Ordinal));
        _ = await Assert.That(html).DoesNotContain("data-theme=");
    }

    [Test]
    public async Task SiteLayout_PreloadsCriticalCssBeforeTheStylesheet()
    {
        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout());

        const string preload =
            "<link rel=\"preload\" as=\"style\" href=\"/_content/NetEvolve.ForgeCMS.Theme.Default/theme.css\" />";
        _ = await Assert.That(html).Contains(preload);
        _ = await Assert
            .That(html.IndexOf(preload, StringComparison.Ordinal))
            .IsLessThan(html.IndexOf("rel=\"stylesheet\"", StringComparison.Ordinal));
    }

    [Test]
    public async Task SiteLayout_Both_LinksIconAfterTheStylesheet()
    {
        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout());

        await AssertIconLinkAsync(html);
    }

    [Test]
    public async Task SiteLayout_SingleMode_LinksIconAfterTheStylesheet()
    {
        var html = await ThemeRender.ComponentAsync<DefaultSiteLayout>(
            new() { ["Model"] = ThemeRender.Layout(), ["Modes"] = ColorModes.Light }
        );

        await AssertIconLinkAsync(html);
    }

    [Test]
    public async Task SiteLayout_HasNoFaviconIcoReference() =>
        _ = await Assert
            .That(await ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout()))
            .DoesNotContain("favicon.ico");

    [Test]
    public async Task FaviconSvg_IsPlainXmlWithoutScriptStyleOrExternalReference(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var svg = await File.ReadAllTextAsync(Path.Combine(ThemeRender.ProjectDirectory, "wwwroot", "favicon.svg"), ct);

        var root = System.Xml.Linq.XDocument.Parse(svg).Root!;
        _ = await Assert.That(root.Name.LocalName).IsEqualTo("svg");
        _ = await Assert
            .That(svg)
            .DoesNotContain("<script", StringComparison.OrdinalIgnoreCase)
            .And.DoesNotContain("<style", StringComparison.OrdinalIgnoreCase)
            .And.DoesNotContain("href");
    }

    private static async Task AssertIconLinkAsync(string html)
    {
        const string icon =
            "<link rel=\"icon\" href=\"/_content/NetEvolve.ForgeCMS.Theme.Default/favicon.svg\" type=\"image/svg&#x2B;xml\" />";
        _ = await Assert.That(html).Contains(icon);
        _ = await Assert
            .That(html.IndexOf(icon, StringComparison.Ordinal))
            .IsGreaterThan(html.IndexOf("rel=\"stylesheet\"", StringComparison.Ordinal));
    }

    [Test]
    public async Task SiteLayout_OnlyThemeScriptBlocks_OtherScriptsAreDeferred()
    {
        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout());

        var scripts = ScriptTag().Matches(html).Select(m => m.Value).ToList();

        _ = await Assert.That(scripts.Count).IsEqualTo(2);
        _ = await Assert.That(scripts.Where(s => !s.Contains(" defer", StringComparison.Ordinal)).Count()).IsEqualTo(1);
        _ = await Assert
            .That(scripts.Single(s => !s.Contains(" defer", StringComparison.Ordinal)))
            .Contains("theme.js");
    }

    [Test]
    public async Task SiteLayout_WithStaticAssetMapping_UsesTheFingerprintedAddresses()
    {
        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout(), s =>
            s.AddSingleton(
                new ResourceAssetCollection([
                    Mapped("theme.css", "theme.1a2b3c.css"),
                    Mapped("theme.js", "theme.4d5e6f.js"),
                    Mapped("code.js", "code.7a8b9c.js"),
                ])
            )
        );

        _ = await Assert
            .That(html)
            .Contains("href=\"/_content/NetEvolve.ForgeCMS.Theme.Default/theme.1a2b3c.css\"")
            .And.Contains("src=\"/_content/NetEvolve.ForgeCMS.Theme.Default/theme.4d5e6f.js\"")
            .And.Contains("src=\"/_content/NetEvolve.ForgeCMS.Theme.Default/code.7a8b9c.js\" defer")
            .And.DoesNotContain("theme.css\"");
    }

    private static ResourceAsset Mapped(string name, string hashed) =>
        new(
            $"_content/NetEvolve.ForgeCMS.Theme.Default/{hashed}",
            [new ResourceAssetProperty("label", $"_content/NetEvolve.ForgeCMS.Theme.Default/{name}")]
        );

    [GeneratedRegex("<script[^>]*>")]
    private static partial Regex ScriptTag();

    [Test]
    [Arguments("About", "Sample Site", "<title>About &#x2013; Sample Site</title>")]
    [Arguments("", "Sample Site", "<title>Sample Site</title>")]
    [Arguments("   ", "Sample Site", "<title>Sample Site</title>")]
    [Arguments(
        "<b>A&B</b>",
        "<i>S&S</i>",
        "<title>&lt;b&gt;A&amp;B&lt;/b&gt; &#x2013; &lt;i&gt;S&amp;S&lt;/i&gt;</title>"
    )]
    public async Task SiteLayout_ComposesDocumentTitle(string pageTitle, string siteTitle, string expected)
    {
        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout(pageTitle, siteTitle));

        _ = await Assert.That(html).Contains(expected);
    }

    [Test]
    [Arguments(ColorModes.Light, "light")]
    [Arguments(ColorModes.Dark, "dark")]
    public async Task SiteLayout_SingleMode_FixesModeAndSkipsThemeScript(ColorModes modes, string expected)
    {
        var html = await ThemeRender.ComponentAsync<DefaultSiteLayout>(
            new() { ["Model"] = ThemeRender.Layout(), ["Modes"] = modes }
        );

        _ = await Assert.That(html).Contains($"data-theme=\"{expected}\"").And.DoesNotContain("theme.js");
    }

    [Test]
    public async Task SiteLayout_HasLanguageSkipLinkAndLandmarks()
    {
        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout());

        _ = await Assert
            .That(html)
            .StartsWith("<!DOCTYPE html>")
            .And.Contains("<html lang=\"en-US\"")
            .And.Contains("class=\"forge-skip-link\" href=\"#main\"")
            .And.Contains("<main id=\"main\"")
            .And.Contains("<title>About &#x2013; Sample Site</title>")
            .And.Contains("<link rel=\"stylesheet\" href=\"/_content/NetEvolve.ForgeCMS.Theme.Default/theme.css\" />");
    }

    [Test]
    public async Task SiteLayout_Preview_RendersStaticNoticeFirstInBody()
    {
        var model = ThemeRender.Layout() with { IsPreview = true };

        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), model);

        var body = html[(html.IndexOf("<body", StringComparison.Ordinal))..];
        _ = await Assert
            .That(body)
            .Contains(
                "<div class=\"forge-preview-notice\" role=\"status\">Preview – this content is not published</div>"
            )
            .And.DoesNotContain("style=");
        _ = await Assert
            .That(body.IndexOf("forge-preview-notice", StringComparison.Ordinal))
            .IsLessThan(body.IndexOf("forge-skip-link", StringComparison.Ordinal));
    }

    [Test]
    public async Task SiteLayout_NoPreview_RendersNoNotice()
    {
        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout());

        _ = await Assert.That(html).DoesNotContain("forge-preview-notice").And.DoesNotContain("role=\"status\"");
    }

    [Test]
    public async Task Theme_RegistersEverySlotAndBothModes()
    {
        var services = new ServiceCollection();
        _ = services.AddForgeCms().UseTempAuditDirectory().AddForgeCmsTheme<DefaultTheme>();
        using var provider = services.BuildServiceProvider();
        var resolver = provider.GetRequiredService<IForgeTemplateResolver>();

        foreach (
            var slot in new[]
            {
                typeof(SiteLayout),
                typeof(PageLayout),
                typeof(PostLayout),
                typeof(PostList),
                typeof(PostCard),
                typeof(Navigation),
                typeof(Header),
                typeof(Footer),
                typeof(Sidebar),
                typeof(NotFound),
                typeof(ThemeToggle),
                typeof(NoteDirective),
            }
        )
        {
            _ = await Assert.That(resolver.Resolve(slot)).IsNotNull();
        }

        _ = await Assert
            .That(provider.GetRequiredService<IOptions<ForgeThemeOptions>>().Value.SupportedColorModes)
            .IsEqualTo(ColorModes.Both);
    }

    [Test]
    public async Task Dates_RenderAsIsoTimeElement()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(PostLayout),
            new PostModel("T", new DateTimeOffset(2026, 3, 9, 23, 30, 0, TimeSpan.FromHours(-5)), ThemeRender.Text("b"))
        );

        _ = await Assert.That(html).Contains("<time datetime=\"2026-03-09\">2026-03-09</time>");
    }

    [Test]
    public async Task NoteDirective_UnknownKind_FallsBackToNote()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(NoteDirective),
            new NoteModel("x\" onclick=\"y", ThemeRender.Text("b"))
        );

        _ = await Assert.That(html).Contains("forge-note--note").And.DoesNotContain("onclick");
    }
}
