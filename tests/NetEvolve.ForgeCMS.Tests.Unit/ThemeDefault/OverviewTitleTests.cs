namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public class OverviewTitleTests
{
    private static readonly Uri Url = new("/x/", UriKind.Relative);

    private static SiteLayoutModel Layout(string language, HeadPageKind kind, TermKind? term) =>
        ThemeRender.Layout(pageTitle: "English") with
        {
            Language = language,
            Head = new HeadModel
            {
                Title = "English",
                Kind = kind,
                Term = term,
            },
        };

    [Test]
    [Arguments("de", HeadPageKind.TermOverview, TermKind.Tag, "Schlagw&#xF6;rter")]
    [Arguments("de", HeadPageKind.TermOverview, TermKind.Category, "Kategorien")]
    [Arguments("de", HeadPageKind.AuthorOverview, null, "Autoren")]
    [Arguments("en", HeadPageKind.TermOverview, TermKind.Tag, "Tags")]
    [Arguments("en", HeadPageKind.TermOverview, TermKind.Category, "Categories")]
    [Arguments("en", HeadPageKind.AuthorOverview, null, "Authors")]
    [Arguments("xx", HeadPageKind.AuthorOverview, null, "Authors")]
    public async Task DocumentTitle_FollowsTheLanguage(
        string language,
        HeadPageKind kind,
        TermKind? term,
        string expected
    )
    {
        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), Layout(language, kind, term));

        _ = await Assert.That(html).Contains($"<title>{expected}");
        _ = await Assert.That(html).Contains("Sample Site</title>");
    }

    [Test]
    [Arguments(HeadPageKind.TermPage)]
    [Arguments(HeadPageKind.Author)]
    [Arguments(HeadPageKind.Page)]
    public async Task OtherPageKinds_KeepThePageTitle(HeadPageKind kind)
    {
        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), Layout("de", kind, TermKind.Tag));

        _ = await Assert.That(html).Contains("<title>English &#x2013; Sample Site</title>");
    }

    [Test]
    public async Task TermOverviewWithoutKind_KeepsThePageTitle()
    {
        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), Layout("de", HeadPageKind.TermOverview, null));

        _ = await Assert.That(html).Contains("<title>English &#x2013; Sample Site</title>");
    }

    [Test]
    [Arguments("en", TermKind.Tag, "Tags")]
    [Arguments("en", TermKind.Category, "Categories")]
    [Arguments("de", TermKind.Category, "Kategorien")]
    public async Task TermOverview_HeadingFollowsTheKindAndLanguage(string language, TermKind kind, string heading)
    {
        var model = new TermOverviewModel("Ignored", kind, [new TermItem("a<b", Url, 3), new TermItem("plain", Url)]);

        var html = await ThemeRender.SlotInAsync(language, typeof(TermOverview), model);

        _ = await Assert
            .That(html)
            .IsEqualTo(
                $"<section class=\"forge-term-overview\"><h1>{heading}</h1><ul>"
                    + "<li><a href=\"/x/\">a&lt;b</a> (3)</li><li><a href=\"/x/\">plain</a></li></ul></section>"
            );
    }

    [Test]
    [Arguments("en", "Authors")]
    [Arguments("de", "Autoren")]
    public async Task AuthorOverview_HeadingFollowsTheLanguage_AndEncodesNames(string language, string heading)
    {
        var model = new AuthorOverviewModel("Ignored", [new AuthorOverviewItem("<i>Eve</i>", Url, 12)]);

        var html = await ThemeRender.SlotInAsync(language, typeof(AuthorOverview), model);

        _ = await Assert
            .That(html)
            .IsEqualTo(
                $"<section class=\"forge-author-overview\"><h1>{heading}</h1><ul>"
                    + "<li><a href=\"/x/\">&lt;i&gt;Eve&lt;/i&gt;</a> (12)</li></ul></section>"
            );
    }
}
