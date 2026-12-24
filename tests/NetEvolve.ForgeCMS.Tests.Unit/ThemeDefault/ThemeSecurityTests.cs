namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public partial class ThemeSecurityTests
{
    private const string Xss = "\"><script>alert(1)</script>";

    [GeneratedRegex(@"<script(?![^>]*\ssrc=""/)[^>]*>|<script[^>]*>[^<]", RegexOptions.IgnoreCase)]
    private static partial Regex InlineScript();

    [GeneratedRegex(@"\son[a-z]+\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex EventHandler();

    [GeneratedRegex(@"https?://|(href|src|action)\s*=\s*[""']?//", RegexOptions.IgnoreCase)]
    private static partial Regex ExternalUrl();

    private const string SvgNamespace = "xmlns=\"http://www.w3.org/2000/svg\"";

    // The SVG namespace declaration is an identifier, not a fetch; it is the one URL a standalone SVG file must contain.
    private static bool HasExternalUrl(string text) =>
        ExternalUrl().IsMatch(text.Replace(SvgNamespace, "", StringComparison.Ordinal));

    private static bool HasSvgCode(string text) =>
        text.Contains("<script", StringComparison.OrdinalIgnoreCase)
        || text.Contains("<style", StringComparison.OrdinalIgnoreCase);

    [Test]
    [Arguments("<svg xmlns=\"http://www.w3.org/2000/svg\"><path/></svg>", false, false)]
    [Arguments(
        "<svg xmlns=\"http://www.w3.org/2000/svg\"><image href=\"https://evil.example/x.png\"/></svg>",
        true,
        false
    )]
    [Arguments("<svg xmlns=\"http://evil.example/svg\"><path/></svg>", true, false)]
    [Arguments("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>", false, true)]
    [Arguments("<svg xmlns=\"http://www.w3.org/2000/svg\"><style>a{}</style></svg>", false, true)]
    public async Task SvgScan_ExemptsOnlyTheNamespaceDeclaration(string svg, bool externalUrl, bool code)
    {
        ArgumentNullException.ThrowIfNull(svg);
        _ = await Assert.That(HasExternalUrl(svg)).IsEqualTo(externalUrl);
        _ = await Assert.That(HasSvgCode(svg)).IsEqualTo(code);
    }

    private static readonly Uri Hostile = new("javascript:alert(1)");
    private static readonly Uri ProtocolRelative = new("//evil.example/x", UriKind.Relative);
    private static readonly DateTimeOffset Date = new(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);

    private static PostCardModel EvilCard(Uri url) => new(url, Xss, Date, Xss);

    private static async Task<IReadOnlyList<(string Name, string Html)>> AllSlotsAsync(Uri url)
    {
        var nav = new NavigationModel([new NavigationItem(Xss, url)]);
        var layout = new SiteLayoutModel(
            Xss,
            Xss,
            "en\"><script>",
            ThemeRender.Text(Xss),
            new HeaderModel(Xss, nav),
            new SidebarModel(nav),
            new FooterModel(Xss, nav)
        );
        (Type Slot, ForgeModel Model)[] slots =
        [
            (typeof(SiteLayout), layout),
            (typeof(PageLayout), new PageModel(Xss, ThemeRender.Text(Xss))),
            (typeof(PostLayout), new PostModel(Xss, Date, ThemeRender.Text(Xss))),
            (typeof(PostList), new PostListModel(Xss, [EvilCard(url)], 2, 3, url, url, ThemeRender.Text(Xss))),
            (typeof(PostCard), EvilCard(url)),
            (typeof(Navigation), nav),
            (typeof(Header), layout.Header),
            (typeof(Footer), layout.Footer),
            (typeof(Sidebar), layout.Sidebar),
            (typeof(NotFound), new NotFoundModel(Xss)),
            (typeof(ThemeToggle), new ThemeToggleModel(ColorModes.Both)),
            (typeof(NoteDirective), new NoteModel(Xss, ThemeRender.Text(Xss))),
        ];
        var result = new List<(string, string)>();
        foreach (var (slot, model) in slots)
        {
            result.Add((slot.Name, await ThemeRender.SlotAsync(slot, model)));
        }
        return result;
    }

    [Test]
    public async Task HostileValues_AreEncodedInEverySlot()
    {
        foreach (var (name, html) in await AllSlotsAsync(new Uri("/ok", UriKind.Relative)))
        {
            _ = await Assert.That(html).DoesNotContain("<script>alert").Because(name);
            _ = await Assert.That(html).DoesNotContain("\"><script").Because(name);
        }
    }

    [Test]
    [Arguments("javascript:alert(1)")]
    [Arguments("data:text/html,x")]
    [Arguments("vbscript:x")]
    public async Task HostileAddresses_AreNeverEmittedAsLinks(string address)
    {
        foreach (var (name, html) in await AllSlotsAsync(new Uri(address)))
        {
            _ = await Assert.That(html).DoesNotContain(address).Because(name);
        }
    }

    [Test]
    public async Task ProtocolRelativeAddress_IsNotEmittedAsLink()
    {
        foreach (var (name, html) in await AllSlotsAsync(ProtocolRelative))
        {
            _ = await Assert.That(html).DoesNotContain("evil.example").Because(name);
        }
    }

    [Test]
    public async Task HostileAddress_RendersTextWithoutLink()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(Navigation),
            new NavigationModel([new NavigationItem("Go", Hostile)])
        );

        _ = await Assert.That(html).Contains("Go").And.DoesNotContain("href");
    }

    [Test]
    [Arguments("https://example.org/a")]
    [Arguments("/relative/path")]
    public async Task SafeAddresses_AreLinked(string address)
    {
        var html = await ThemeRender.SlotAsync(
            typeof(Navigation),
            new NavigationModel([new NavigationItem("Go", new Uri(address, UriKind.RelativeOrAbsolute))])
        );

        _ = await Assert.That(html).Contains($"href=\"{address}\"");
    }

    [Test]
    public async Task RenderedSlots_HaveNoInlineScriptHandlersOrExternalUrls()
    {
        var safe = await AllSlotsAsync(new Uri("/ok", UriKind.Relative));
        var layout = await ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout());
        foreach (var (name, html) in safe.Append(("SiteLayout-plain", layout)))
        {
            _ = await Assert
                .That(InlineScript().IsMatch(html.Replace(Xss, "x", StringComparison.Ordinal)))
                .IsFalse()
                .Because(name);
            _ = await Assert.That(EventHandler().IsMatch(html)).IsFalse().Because(name);
            _ = await Assert.That(html).DoesNotContain("javascript:", StringComparison.OrdinalIgnoreCase).Because(name);
            _ = await Assert.That(html).DoesNotContain(" style=").Because(name);
            _ = await Assert.That(html).DoesNotContain("nonce").Because(name);
        }
        _ = await Assert.That(ExternalUrl().IsMatch(layout)).IsFalse();
    }

    [Test]
    public async Task ShippedFiles_HaveNoInlineCodeOrExternalUrls(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var wwwroot = Path.Combine(ThemeRender.ProjectDirectory, "wwwroot");
        var files = Directory
            .EnumerateFiles(wwwroot, "*", SearchOption.AllDirectories)
            .Where(f =>
                !f.EndsWith("highlight.min.js", StringComparison.Ordinal)
                && !f.EndsWith("LICENSE", StringComparison.Ordinal)
            )
            .ToList();
        _ = await Assert.That(files.Count).IsGreaterThanOrEqualTo(3);

        foreach (var file in files)
        {
            var text = await File.ReadAllTextAsync(file, cancellationToken);
            _ = await Assert.That(HasExternalUrl(text)).IsFalse().Because(file);
            if (file.EndsWith(".svg", StringComparison.Ordinal))
            {
                _ = await Assert.That(HasSvgCode(text)).IsFalse().Because(file);
            }
            _ = await Assert.That(text).DoesNotContain("javascript:").Because(file);
            _ = await Assert.That(text).DoesNotContain("@import").Because(file);
            _ = await Assert.That(text).DoesNotContain("url(").Because(file);
            if (file.EndsWith(".js", StringComparison.Ordinal))
            {
                _ = await Assert
                    .That(text)
                    .DoesNotContain("eval(")
                    .And.DoesNotContain("innerHTML")
                    .And.DoesNotContain("outerHTML")
                    .And.DoesNotContain("document.write")
                    .And.DoesNotContain("insertAdjacentHTML")
                    .And.DoesNotContain("new Function")
                    .Because(file);
                _ = await Assert.That(EventHandler().IsMatch(text)).IsFalse().Because(file);
            }
        }
    }

    [Test]
    public async Task ThemeJs_ReadsStorageDefensivelyAndAcceptsOnlyKnownValues(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var js = await File.ReadAllTextAsync(
            Path.Combine(ThemeRender.ProjectDirectory, "wwwroot", "theme.js"),
            cancellationToken
        );

        _ = await Assert
            .That(js)
            .Contains("try")
            .And.Contains("catch")
            .And.Contains("\"forgecms-theme\"")
            .And.Contains("=== \"light\"")
            .And.Contains("=== \"dark\"");
    }

    [Test]
    public async Task SourceFiles_NeverUseMarkupString(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (
            var file in Directory.EnumerateFiles(ThemeRender.ProjectDirectory, "*.razor", SearchOption.AllDirectories)
        )
        {
            var text = await File.ReadAllTextAsync(file, cancellationToken);
            _ = await Assert.That(text).DoesNotContain("MarkupString").Because(file);
            _ = await Assert
                .That(Regex.Count(text, "<script"))
                .IsEqualTo(Regex.Count(text, "<script src=\"@Asset\\(\""))
                .Because(file);
        }
    }
}
