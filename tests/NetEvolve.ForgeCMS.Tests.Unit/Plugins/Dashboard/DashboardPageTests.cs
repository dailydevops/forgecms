namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Dashboard;

using System.Globalization;
using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Plugins.Dashboard;

public class DashboardPageTests
{
    private sealed class German : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentUICulture;
        private readonly CultureInfo _previousCulture = CultureInfo.CurrentCulture;

        public German()
        {
            CultureInfo.CurrentUICulture = new CultureInfo("de");
            CultureInfo.CurrentCulture = new CultureInfo("de");
        }

        public void Dispose()
        {
            CultureInfo.CurrentUICulture = _previous;
            CultureInfo.CurrentCulture = _previousCulture;
        }
    }

    private static void Seed(DashboardHost host) =>
        host.Metrics.Report = new MetricsReport(
            [
                DashboardHost.Day(28, 4, 1, ("/", 10), ("/blog/a/", 5), (MetricsLimits.CollectiveKey, 2)),
                DashboardHost.Day(29, 0, 0, ("/", 20), ("/blog/b/", 8)),
                DashboardHost.Day(30, 6, 3, ("/", 7)),
            ],
            false
        );

    // ---- reads: bounded, one range, no write path ---------------------------------------------------------

    [Test]
    public async Task Page_ReadsOneRange_OfThirtyUtcDays()
    {
        using var host = new DashboardHost();

        _ = host.Render();

        var query = await Assert.That(host.Metrics.Queries).HasSingleItem();
        _ = await Assert.That(query!.To).IsEqualTo(DashboardHost.Today);
        _ = await Assert.That(query.To.DayNumber - query.From.DayNumber + 1).IsEqualTo(30);
        query.Validate();
    }

    [Test]
    public async Task Page_ReadsContentAndAssetsWithPageSizeOne()
    {
        using var host = new DashboardHost();

        _ = host.Render();

        _ = await Assert.That(host.Content.Queries.Count).IsEqualTo(2);
        _ = await Assert.That(host.Content.Queries.All(q => q.PageSize == 1)).IsTrue();
        _ = await Assert.That(host.Content.Queries.Count(q => q.IncludeDrafts)).IsEqualTo(1);
        _ = await Assert.That(host.Assets.Queries).HasSingleItem();
        _ = await Assert.That(host.Assets.Queries[0].PageSize).IsEqualTo(1);
    }

    [Test]
    public async Task Page_HasNoWritePath_NoParameter_NoFormNoButtonNoInput()
    {
        using var host = new DashboardHost();
        Seed(host);

        var cut = host.Render();

        var parameters = typeof(DashboardPage)
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(p => p.GetCustomAttributes().Any(a => a is ParameterAttribute or SupplyParameterFromQueryAttribute));
        _ = await Assert.That(parameters).IsEmpty();
        _ = await Assert.That(cut.FindAll("form, button, input, select, textarea, a")).IsEmpty();
        _ = await Assert.That(cut.Markup).DoesNotContain("script");
        _ = await Assert.That(cut.Markup).DoesNotContain("style=");
    }

    // ---- content ------------------------------------------------------------------------------------------

    [Test]
    public async Task ContentAndAssetFigures_AreShown()
    {
        using var host = new DashboardHost();
        foreach (var (slug, draft) in new[] { ("a", false), ("b", true), ("c", false) })
        {
            _ = await host.Content.Inner.SaveAsync(
                new ContentItem
                {
                    Id = ContentId.New(),
                    Collection = "blog",
                    Path = new ContentPath($"blog/{slug}.md"),
                    Title = slug,
                    Draft = draft,
                    Body = "x",
                    Order = 1,
                    Metadata = new Dictionary<string, object?>(),
                },
                null,
                default
            );
        }

        var cut = host.Render();

        var rows = cut.FindAll("#dashboard-content tbody tr").Select(r => r.QuerySelector("td")!.TextContent).ToArray();
        _ = await Assert.That(rows).IsEquivalentTo(["3", "2", "0"]);
    }

    [Test]
    public async Task FailingContentStore_ShowsTheNeutralMessage_AndTheRestStillRenders()
    {
        using var host = new DashboardHost(failContent: true);
        Seed(host);

        var cut = host.Render();

        _ = await Assert.That(cut.Markup).DoesNotContain("secret-content-detail");
        _ = await Assert.That(cut.Markup).DoesNotContain("InvalidOperationException");
        var rows = cut.FindAll("#dashboard-content tbody tr");
        _ = await Assert.That(rows[0].TextContent).Contains("could not be read");
        _ = await Assert.That(rows[1].TextContent).Contains("could not be read");
        _ = await Assert.That(rows[2].QuerySelector("td")!.TextContent).IsEqualTo("0");
        _ = await Assert.That(cut.FindAll("#dashboard-views tbody tr")).IsNotEmpty();
    }

    [Test]
    public async Task FailingAssetStore_ShowsTheNeutralMessage_AndTheRestStillRenders()
    {
        using var host = new DashboardHost(failAssets: true);

        var cut = host.Render();

        _ = await Assert.That(cut.Markup).DoesNotContain("secret-asset-detail");
        var rows = cut.FindAll("#dashboard-content tbody tr");
        _ = await Assert.That(rows[0].QuerySelector("td")!.TextContent).IsEqualTo("0");
        _ = await Assert.That(rows[2].TextContent).Contains("could not be read");
    }

    // ---- views --------------------------------------------------------------------------------------------

    [Test]
    public async Task Views_PerDay_AreListedForAllThirtyDays_NewestFirst_LabeledUtc()
    {
        using var host = new DashboardHost();
        Seed(host);

        var cut = host.Render();

        var rows = cut.FindAll("#dashboard-views tbody tr");
        _ = await Assert.That(rows.Count).IsEqualTo(30);
        _ = await Assert.That(rows[0].QuerySelector("th")!.TextContent).IsEqualTo("2031-05-30");
        _ = await Assert.That(rows[0].QuerySelector("td")!.TextContent).Contains("7");
        _ = await Assert.That(rows[1].QuerySelector("td")!.TextContent).Contains("28");
        _ = await Assert.That(rows[2].QuerySelector("td")!.TextContent).Contains("17");
        _ = await Assert.That(rows[3].QuerySelector("td")!.TextContent).Contains("0");
        _ = await Assert.That(cut.Find("#dashboard-views thead").TextContent).Contains("UTC");
    }

    [Test]
    public async Task Top_ListsTheTwentyMostViewedAddresses_AndTheCollectiveRow()
    {
        using var host = new DashboardHost();
        var views = Enumerable.Range(1, 25).Select(i => ($"/p{i:00}/", (long)i)).ToList();
        views.Add((MetricsLimits.CollectiveKey, 1000L));
        host.Metrics.Report = new MetricsReport([DashboardHost.Day(30, 0, 0, [.. views])], false);

        var cut = host.Render();

        var rows = cut.FindAll("#dashboard-top tbody tr");
        _ = await Assert.That(rows.Count).IsEqualTo(21);
        _ = await Assert.That(rows[0].QuerySelector("th")!.TextContent).IsEqualTo("/p25/");
        _ = await Assert.That(rows[19].QuerySelector("th")!.TextContent).IsEqualTo("/p06/");
        _ = await Assert.That(rows[20].QuerySelector("th")!.TextContent).IsEqualTo("(other)");
        // 1000 collective + 5+4+3+2+1 from the addresses beyond the top twenty.
        _ = await Assert.That(rows[20].QuerySelector("td")!.TextContent).Contains("1,015");
    }

    [Test]
    public async Task HasMore_ShowsTheNotice_OtherwiseNot()
    {
        using var host = new DashboardHost();
        host.Metrics.Report = new MetricsReport([], true);
        _ = await Assert.That(host.Render().FindAll("#dashboard-has-more")).HasSingleItem();

        using var other = new DashboardHost();
        _ = await Assert.That(other.Render().FindAll("#dashboard-has-more")).IsEmpty();
    }

    [Test]
    public async Task EmptyStore_ShowsZeroDays_AndAnEmptyTopMessage_NoSearchTable()
    {
        using var host = new DashboardHost();

        var cut = host.Render();

        _ = await Assert.That(cut.FindAll("#dashboard-views tbody tr").Count).IsEqualTo(30);
        _ = await Assert.That(cut.FindAll("#dashboard-top")).IsEmpty();
        _ = await Assert.That(cut.Find("#dashboard-top-empty").TextContent).Contains("No page views");
        _ = await Assert.That(cut.FindAll("#dashboard-searches")).IsEmpty();
    }

    [Test]
    public async Task FailingMetricsStore_ShowsTheNeutralMessage_WithoutDetails()
    {
        using var host = new DashboardHost();
        host.Metrics.Fail = true;

        var cut = host.Render();

        _ = await Assert.That(cut.Markup).DoesNotContain("secret-store-detail");
        _ = await Assert.That(cut.Find("#dashboard-views-error").TextContent).Contains("could not be read");
        _ = await Assert.That(cut.FindAll("#dashboard-views")).IsEmpty();
        _ = await Assert.That(cut.FindAll("#dashboard-top")).IsEmpty();
    }

    [Test]
    public async Task Addresses_WithMarkup_AreEncoded()
    {
        using var host = new DashboardHost();
        host.Metrics.Report = new MetricsReport(
            [DashboardHost.Day(30, 0, 0, ("/<script>alert(1)</script>/\"x\"", 3))],
            false
        );

        var cut = host.Render();

        _ = await Assert.That(cut.Markup).DoesNotContain("<script>");
        _ = await Assert.That(cut.Markup).Contains("&lt;script&gt;alert(1)&lt;/script&gt;");
        _ = await Assert.That(cut.Find("#dashboard-top tbody th").TextContent).Contains("<script>alert(1)</script>");
    }

    [Test]
    public async Task Bars_AreMeterElements_WithAVisibleNumber()
    {
        using var host = new DashboardHost();
        Seed(host);

        var cut = host.Render();

        var meters = cut.FindAll("#dashboard-views tbody td meter");
        _ = await Assert.That(meters.Count).IsEqualTo(30);
        var first = cut.FindAll("#dashboard-views tbody tr")[0].QuerySelector("td")!;
        _ = await Assert.That(first.QuerySelector("meter")!.GetAttribute("value")).IsEqualTo("7");
        _ = await Assert.That(first.QuerySelector("meter")!.GetAttribute("max")).IsEqualTo("28");
        _ = await Assert.That(first.QuerySelector("span")!.TextContent).IsEqualTo("7");
    }

    // ---- searches -----------------------------------------------------------------------------------------

    [Test]
    public async Task Searches_AreShown_OnlyWhenSomeDayHasSearches_WithTheShareWithoutResults()
    {
        using var host = new DashboardHost();
        Seed(host);

        var cut = host.Render();

        _ = await Assert.That(cut.FindAll("#dashboard-searches tbody tr").Count).IsEqualTo(30);
        // 10 searches, 4 without results: 40 %.
        _ = await Assert.That(cut.Find("#dashboard-search-share").TextContent).Contains("40");
    }

    // ---- notices ------------------------------------------------------------------------------------------

    [Test]
    public async Task Page_StatesCrawlersAndRevalidations()
    {
        using var host = new DashboardHost();

        var text = host.Render().Find("#dashboard-notes").TextContent;

        _ = await Assert.That(text).Contains("crawlers");
        _ = await Assert.That(text).Contains("304");
    }

    [Test]
    public async Task InMemoryStore_ShowsTheNotice_PersistentStoreDoesNot()
    {
        using var memory = new DashboardHost(persistent: false);
        using var files = new DashboardHost(persistent: true);

        _ = await Assert.That(memory.Render().Find("#dashboard-in-memory").TextContent).Contains("memory");
        _ = await Assert.That(files.Render().FindAll("#dashboard-in-memory")).IsEmpty();
    }

    // ---- technical figures --------------------------------------------------------------------------------

    [Test]
    public async Task TechnicalFigures_AreLabeledSinceStart_AndShowNoTagValues()
    {
        using var host = new DashboardHost();

        var cut = host.Render();

        _ = await Assert.That(cut.Find("#dashboard-technical caption").TextContent).Contains("since start");
        _ = await Assert.That(cut.FindAll("#dashboard-technical tbody tr")).IsNotEmpty();
        _ = await Assert.That(cut.Find("#dashboard-technical").TextContent).DoesNotContain("/");
    }

    // ---- accessibility and snapshots ----------------------------------------------------------------------

    [Test]
    public async Task Tables_HaveCaptionsAndColumnHeaders()
    {
        using var host = new DashboardHost();
        Seed(host);

        var cut = host.Render();

        foreach (var table in cut.FindAll("table"))
        {
            _ = await Assert.That(table.QuerySelector("caption")).IsNotNull();
            _ = await Assert.That(table.QuerySelectorAll("thead th[scope=col]")).IsNotEmpty();
        }
    }

    [Test]
    public async Task Page_English_MatchesSnapshot()
    {
        using var host = new DashboardHost(persistent: false);
        Seed(host);
        host.FeedTechnicalFigures();

        var cut = host.Render();

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    public async Task Page_German_MatchesSnapshot()
    {
        using var culture = new German();
        using var host = new DashboardHost(persistent: false);
        Seed(host);
        host.FeedTechnicalFigures();

        var cut = host.Render();

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    [Arguments("en", "de-DE", "en-US")]
    [Arguments("de", "de-DE", "en-US")]
    [Arguments("de", "fr-FR", "ar-SA")]
    public async Task Page_Numbers_DoNotDependOnTheHostCulture(string ui, string first, string second)
    {
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            string Markup(string culture)
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                CultureInfo.CurrentUICulture = new CultureInfo(ui);
                using var host = new DashboardHost(persistent: false);
                Seed(host);
                host.FeedTechnicalFigures();
                return host.Render().Markup;
            }

            var a = Markup(first);
            var b = Markup(second);

            _ = await Assert.That(b).IsEqualTo(a);
            _ = await Assert.That(a).Contains("40.0%");
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }
}
