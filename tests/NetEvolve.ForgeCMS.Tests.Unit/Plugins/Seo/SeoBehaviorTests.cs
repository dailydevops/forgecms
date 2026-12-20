namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Seo;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Plugins.Seo;
using static SeoTestHost;

public class SeoBehaviorTests
{
    // ---- options validation: invalid values stop the start ----

    [Test]
    [Arguments(49)]
    [Arguments(301)]
    [Arguments(0)]
    public async Task AddSeo_DescriptionMaxLengthOutOfRange_Throws(int value, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var builder = Builder(out _);

        _ = await Assert.That(() => builder.AddSeo(o => o.DescriptionMaxLength = value)).Throws<ArgumentException>();
    }

    [Test]
    [Arguments(50)]
    [Arguments(300)]
    public async Task AddSeo_DescriptionMaxLengthAtTheLimits_Works(int value, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var builder = Builder(out _);

        _ = await Assert.That(() => builder.AddSeo(o => o.DescriptionMaxLength = value)).ThrowsNothing();
    }

    [Test]
    public async Task AddSeo_MoreThanTwentyRobotsDisallow_Throws_TwentyWork(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var paths = Enumerable.Range(0, 21).Select(i => $"/p{i}").ToArray();
        var builder = Builder(out _);

        _ = await Assert
            .That(() =>
                builder.AddSeo(o =>
                {
                    foreach (var p in paths)
                    {
                        o.RobotsDisallow.Add(p);
                    }
                })
            )
            .Throws<ArgumentException>();
        _ = Builder(out _)
            .AddSeo(o =>
            {
                foreach (var p in paths.Take(20))
                {
                    o.RobotsDisallow.Add(p);
                }
            });
    }

    [Test]
    public async Task AddSeo_NullRobotsDisallowEntry_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var builder = Builder(out _);

        _ = await Assert.That(() => builder.AddSeo(o => o.RobotsDisallow.Add(null!))).Throws<ArgumentException>();
    }

    [Test]
    public async Task AddSeo_NullBuilder_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(() => SeoExtensions.AddSeo(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task AddSeo_InvalidDefaultImage_DoesNotStopTheStart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var builder = Builder(out _);

        _ = await Assert.That(() => builder.AddSeo(o => o.DefaultImage = "javascript:alert(1)")).ThrowsNothing();
    }

    [Test]
    public async Task Defaults_AreTheAgreedOnes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var o = new SeoOptions();

        _ = await Assert.That(o.OpenGraph && o.JsonLd && o.FeedLinks && o.Robots).IsTrue();
        _ = await Assert.That(o.DefaultImage).IsNull();
        _ = await Assert.That(o.DescriptionMaxLength).IsEqualTo(160);
        _ = await Assert.That(o.RobotsDisallow).IsEmpty();
    }

    // ---- robots.txt rules ----

    private static IReadOnlyList<RobotsRule> Rules(Action<SeoOptions>? options = null)
    {
        using var provider = Provider(options);
        return [.. provider.GetRequiredService<ForgePluginRegistration>().RobotsGroups.SelectMany(g => g.Rules)];
    }

    [Test]
    public async Task Robots_Default_DisallowsTheSearchForEveryCrawler(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var provider = Provider();

        var groups = provider.GetRequiredService<ForgePluginRegistration>().RobotsGroups;

        _ = await Assert.That(groups.Count).IsEqualTo(1);
        _ = await Assert.That(groups[0].UserAgent).IsEqualTo("*");
        _ = await Assert.That(groups[0].Rules).IsEquivalentTo([new RobotsRule(RobotsRuleKind.Disallow, "/search")]);
    }

    [Test]
    public async Task Robots_RobotsDisallow_AddsPathsInOrder_WithoutChecking(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var rules = Rules(o =>
        {
            o.RobotsDisallow.Add("/private/");
            o.RobotsDisallow.Add("not a path");
        });

        _ = await Assert.That(rules.Select(r => r.Path)).IsEquivalentTo(["/search", "/private/", "not a path"]);
        _ = await Assert.That(rules.All(r => r.Kind == RobotsRuleKind.Disallow)).IsTrue();
    }

    [Test]
    public async Task Robots_Switch_Off_ContributesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var provider = Provider(o => o.Robots = false);

        _ = await Assert.That(provider.GetRequiredService<ForgePluginRegistration>().RobotsGroups).IsEmpty();
    }

    // ---- switches ----

    private static HeadModel Full() =>
        Base(HeadPageKind.Article, "/posts/a") with
        {
            Image = U("/i.png"),
            Published = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            Authors = ["Jane Doe"],
            Breadcrumbs = [new("Example Site", U("/")), new("A", U("/posts/a"))],
            IsDraft = true,
        };

    [Test]
    public async Task Switch_OpenGraphOff_DropsOgAndTwitterTags_KeepsTheRest(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var html = await RenderAsync(Full(), o => o.OpenGraph = false, ct: ct);

        _ = await Assert.That(html).DoesNotContain("og:").And.DoesNotContain("twitter:").And.DoesNotContain("article:");
        _ = await Assert
            .That(html)
            .Contains("name=\"description\"")
            .And.Contains("rel=\"alternate\"")
            .And.Contains("ld+json")
            .And.Contains("noindex");
    }

    [Test]
    public async Task Switch_JsonLdOff_DropsTheScripts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var html = await RenderAsync(Full(), o => o.JsonLd = false, ct: ct);

        _ = await Assert.That(html).DoesNotContain("<script").And.Contains("og:title");
    }

    [Test]
    public async Task Switch_FeedLinksOff_DropsTheFeedLinks(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var html = await RenderAsync(Full(), o => o.FeedLinks = false, ct: ct);

        _ = await Assert.That(html).DoesNotContain("<link").And.Contains("og:title");
    }

    [Test]
    [Arguments(HeadPageKind.Search, false)]
    [Arguments(HeadPageKind.NotFound, false)]
    [Arguments(HeadPageKind.Article, true)]
    public async Task Switch_RobotsOff_StillWritesNoindex(HeadPageKind kind, bool draft, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var html = await RenderAsync(Base(kind, "/x") with { IsDraft = draft }, o => o.Robots = false, ct: ct);

        _ = await Assert.That(html).Contains("<meta name=\"robots\" content=\"noindex\">");
    }

    [Test]
    public async Task Output_HasNoCanonicalNoHreflang_NoThirdPartyResource(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var model = Full() with { CanonicalUrl = U("/posts/a"), Alternates = [new("de", U("/de/posts/a"))] };

        var html = await RenderAsync(model, ct: ct);

        _ = await Assert.That(html).DoesNotContain("canonical").And.DoesNotContain("hreflang");
        _ = await Assert.That(html).DoesNotContain("src=").And.DoesNotContain("<style");
    }

    // ---- noindex ----

    [Test]
    [Arguments(HeadPageKind.Search, true)]
    [Arguments(HeadPageKind.NotFound, true)]
    [Arguments(HeadPageKind.Article, false)]
    [Arguments(HeadPageKind.Home, false)]
    public async Task Noindex_OnlyForSearchNotFoundAndDraft(HeadPageKind kind, bool expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var html = await RenderAsync(new HeadModel { Title = "t", Kind = kind }, ct: ct);

        _ = await Assert
            .That(html.Contains("<meta name=\"robots\" content=\"noindex\">", StringComparison.Ordinal))
            .IsEqualTo(expected);
    }

    // ---- multilingual ----

    [Test]
    public async Task Locale_UsesUnderscore_AlternatesSkipSelfAndDuplicates(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var model = Base(HeadPageKind.Page) with
        {
            Language = "en-US",
            CanonicalUrl = U("/canonical"),
            Alternates =
            [
                new("en-US", U("/p")),
                new("de-AT", U("/de/p")),
                new("de-AT", U("/de/p")),
                new("fr", U("/fr/p")),
            ],
        };

        var html = await RenderAsync(model, ct: ct);

        _ = await Assert.That(html).Contains("<meta property=\"og:locale\" content=\"en_US\" />");
        _ = await Assert.That(html).Contains("<meta property=\"og:locale:alternate\" content=\"de_AT\" />");
        _ = await Assert.That(html).Contains("<meta property=\"og:locale:alternate\" content=\"fr\" />");
        _ = await Assert.That(html.Split("og:locale:alternate").Length - 1).IsEqualTo(2);
        _ = await Assert.That(html).Contains("<meta property=\"og:url\" content=\"https://example.test/canonical\" />");
    }

    [Test]
    public async Task OgUrl_FallsBackToTheUrl_AndIsAbsentWithoutBoth(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var withUrl = await RenderAsync(Base(HeadPageKind.Page, "/x"), ct: ct);
        var none = await RenderAsync(Base(HeadPageKind.Page) with { Url = null }, ct: ct);

        _ = await Assert.That(withUrl).Contains("og:url\" content=\"https://example.test/x\"");
        _ = await Assert.That(none).DoesNotContain("og:url");
    }

    // ---- description ----

    [Test]
    public async Task Shorten_FittingText_IsUnchanged(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var text = new string('a', 50);

        _ = await Assert.That(SeoText.Shorten(text, 50)).IsEqualTo(text);
    }

    [Test]
    public async Task Shorten_CutsAtAWordBoundary_WithinTheLimit(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var text = "alpha beta gamma delta epsilon zeta eta theta iota kappa lambda mu nu xi";

        var result = SeoText.Shorten(text, 50);

        _ = await Assert.That(result).IsEqualTo("alpha beta gamma delta epsilon zeta eta theta\u2026");
        _ = await Assert.That(result.Length <= 50).IsTrue();
    }

    [Test]
    public async Task Shorten_WithoutSpace_CutsAtATextElementBoundary(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var text = new string('a', 48) + "\U0001F600\U0001F600\U0001F600";

        var result = SeoText.Shorten(text, 50);

        _ = await Assert.That(result.Length <= 50).IsTrue();
        _ = await Assert.That(result.Any(char.IsLowSurrogate) && !result.Any(char.IsHighSurrogate)).IsFalse();
        _ = await Assert.That(result).EndsWith("\u2026");
    }

    [Test]
    public async Task Description_OgIsShortened_MetaIsFull(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var text = string.Join(' ', Enumerable.Repeat("word", 70));

        var html = await RenderAsync(
            Base(HeadPageKind.Page) with
            {
                Description = text,
            },
            o => o.DescriptionMaxLength = 60,
            ct: ct
        );

        _ = await Assert.That(html).Contains($"name=\"description\" content=\"{text}\"");
        _ = await Assert
            .That(html)
            .Contains("og:description\" content=\"" + string.Join(' ', Enumerable.Repeat("word", 12)) + "&#x2026;\"");
    }

    // ---- images and SeoImageInvalid ----

    [Test]
    public async Task Image_OwnImage_WinsOverTheDefault_AndSelectsTheLargeCard(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var html = await RenderAsync(
            Base(HeadPageKind.Page) with
            {
                Image = U("/own.png"),
            },
            o => o.DefaultImage = "/default.png",
            ct: ct
        );

        _ = await Assert.That(html).Contains("og:image\" content=\"https://example.test/own.png\"");
        _ = await Assert.That(html).DoesNotContain("default.png").And.Contains("summary_large_image");
    }

    [Test]
    public async Task Image_Default_RelativeIsResolvedAgainstTheBaseUrl(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var html = await RenderAsync(Base(HeadPageKind.Page), o => o.DefaultImage = "/img/d.png", ct: ct);

        _ = await Assert.That(html).Contains("og:image\" content=\"https://example.test/base/img/d.png\"");
    }

    [Test]
    public async Task Image_Default_AbsoluteIsUsed_NoImageMeansSummary(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var with = await RenderAsync(
            Base(HeadPageKind.Page),
            o => o.DefaultImage = "https://cdn.example.test/d.png",
            ct: ct
        );
        var without = await RenderAsync(Base(HeadPageKind.Page), ct: ct);

        _ = await Assert.That(with).Contains("og:image\" content=\"https://cdn.example.test/d.png\"");
        _ = await Assert.That(without).DoesNotContain("og:image").And.Contains("content=\"summary\"");
    }

    [Test]
    [Arguments("javascript:alert(1)")]
    [Arguments("ftp://example.test/a.png")]
    [Arguments("//example.test/a.png")]
    [Arguments("/a/../b.png")]
    [Arguments("/a.png?x=1")]
    [Arguments("/a b.png")]
    [Arguments("https://user:pw@example.test/a.png")]
    [Arguments("relative/a.png")]
    public async Task Image_InvalidDefault_IsLeftOut_AndReported_NeverThrows(string value, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var sink = new RecordingSink();

        var html = await RenderAsync(Base(HeadPageKind.Page), o => o.DefaultImage = value, sink, ct);

        _ = await Assert.That(html).DoesNotContain("og:image").And.Contains("og:title");
        var entry = sink.Entries.Single();
        _ = await Assert.That(entry.Code).IsEqualTo(ContentDiagnosticCodes.SeoImageInvalid);
        _ = await Assert.That(entry.Arguments.Values["kind"]).IsEqualTo("default");
        _ = await Assert.That(entry.Arguments.Values["value"]).IsEqualTo(value);
    }

    [Test]
    public async Task Image_PageImageThatIsNoUsableAddress_IsLeftOut_AndReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var sink = new RecordingSink();
        var model = Base(HeadPageKind.Page) with { Title = "A <page>", Image = new Uri("ftp://example.test/a.png") };

        var html = await RenderAsync(model, o => o.DefaultImage = "/d.png", sink, ct);

        _ = await Assert.That(html).DoesNotContain("og:image");
        var entry = sink.Entries.Single();
        _ = await Assert.That(entry.Arguments.Values["kind"]).IsEqualTo("page");
        _ = await Assert.That(entry.Arguments.Values["page"]).IsEqualTo("A <page>");
    }

    [Test]
    public async Task Image_Invalid_WithoutASink_DoesNotThrow(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var html = await RenderAsync(Base(HeadPageKind.Page), o => o.DefaultImage = "nonsense", ct: ct);

        _ = await Assert.That(html).Contains("og:title");
    }

    [Test]
    public async Task Diagnostics_AreCappedAndDeduplicated(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var sink = new RecordingSink();
        var diagnostics = new SeoDiagnostics(sink);

        for (var i = 0; i < 150; i++)
        {
            diagnostics.PageImageInvalid("p" + i);
            diagnostics.PageImageInvalid("p" + i);
        }

        _ = await Assert.That(sink.Entries.Count).IsEqualTo(SeoDiagnostics.MaxEntries);
    }

    [Test]
    public async Task TheDiagnosticCode_HasAdminRows_ForBothKinds(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var rows = NetEvolve
            .ForgeCMS.Admin.Diagnostics.DiagnosticTexts.Rows.Where(r =>
                r.Code == ContentDiagnosticCodes.SeoImageInvalid
            )
            .ToDictionary(r => r.Kind!, r => r.Arguments);

        _ = await Assert.That(rows["default"]).IsEquivalentTo(["value"]);
        _ = await Assert.That(rows["page"]).IsEquivalentTo(["page"]);
    }
}
