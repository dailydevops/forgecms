namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Seo;

using System.Text.Json;
using System.Text.RegularExpressions;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using static SeoTestHost;

public partial class SeoJsonLdTests
{
    private static readonly string[] Hostile =
    [
        "</script><script>alert(1)</script>",
        "He said \"hi\" \\ and 'bye'",
        "line\u2028sep\u2029para",
        "<!-- & -->",
    ];

    [GeneratedRegex("<script type=\"application/ld\\+json\">(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex Block();

    [Test]
    public async Task HostileValues_NeverCloseTheScript_AndRoundTripThroughJson(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        foreach (var hostile in Hostile)
        {
            var model = Base(HeadPageKind.Article, "/a") with
            {
                Title = hostile,
                Authors = [hostile],
                Breadcrumbs = [new(hostile, U("/")), new(hostile, U("/a"))],
            };

            var html = await RenderAsync(model, ct: ct);

            var blocks = Block().Matches(html);
            _ = await Assert.That(blocks.Count).IsEqualTo(2);
            // Exactly the opening and closing script tags of the two blocks exist; the values added none.
            _ = await Assert.That(html.Split("<script").Length - 1).IsEqualTo(2);
            _ = await Assert.That(html.Split("</script>").Length - 1).IsEqualTo(2);
            foreach (Match block in blocks)
            {
                var json = block.Groups[1].Value;
                _ = await Assert
                    .That(json)
                    .DoesNotContain("<")
                    .And.DoesNotContain("\u2028")
                    .And.DoesNotContain("\u2029");
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var text =
                    root.GetProperty("@type").GetString() == "Article"
                        ? root.GetProperty("headline").GetString()
                        : root.GetProperty("itemListElement")[0].GetProperty("name").GetString();
                _ = await Assert.That(text).IsEqualTo(hostile);
            }
        }
    }

    [Test]
    public async Task LessThan_IsEscapedAsAUnicodeEscape(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var html = await RenderAsync(Base(HeadPageKind.Article) with { Title = "a<b" }, ct: ct);

        _ = await Assert.That(html.Contains("a\\u003Cb", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Breadcrumbs_NeedTwoItems(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var one = await RenderAsync(Base(HeadPageKind.Page) with { Breadcrumbs = [new("Only", U("/"))] }, ct: ct);
        var two = await RenderAsync(
            Base(HeadPageKind.Page) with
            {
                Breadcrumbs = [new("Only", U("/")), new("Two", U("/x"))],
            },
            ct: ct
        );

        _ = await Assert.That(one).DoesNotContain("BreadcrumbList");
        _ = await Assert.That(two).Contains("BreadcrumbList");
    }

    [Test]
    public async Task WebSite_OnlyOnTheStartPage_NoSearchAction_NoOrganization(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var home = await RenderAsync(Base(HeadPageKind.Home, "/"), ct: ct);
        var page = await RenderAsync(Base(HeadPageKind.Page), ct: ct);

        _ = await Assert.That(home).Contains("\"@type\":\"WebSite\"").And.Contains("\"url\":\"https://example.test/\"");
        _ = await Assert.That(home).DoesNotContain("SearchAction").And.DoesNotContain("Organization");
        _ = await Assert.That(page).DoesNotContain("WebSite");
    }

    [Test]
    public async Task Article_OnlyForArticles_AuthorsAreNamesOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var article = await RenderAsync(Base(HeadPageKind.Article) with { Authors = ["Jane Doe"] }, ct: ct);
        var page = await RenderAsync(Base(HeadPageKind.Page), ct: ct);

        _ = await Assert.That(article).Contains("\"author\":[{\"@type\":\"Person\",\"name\":\"Jane Doe\"}]");
        _ = await Assert.That(page).DoesNotContain("\"Article\"");
    }
}
