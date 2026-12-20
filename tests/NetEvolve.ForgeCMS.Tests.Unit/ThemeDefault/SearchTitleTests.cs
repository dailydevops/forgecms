namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public class SearchTitleTests
{
    private static SiteLayoutModel Layout(string language, HeadPageKind kind) =>
        ThemeRender.Layout(pageTitle: "Search") with
        {
            Language = language,
            Head = new HeadModel { Title = "Search", Kind = kind },
        };

    [Test]
    [Arguments("de", "<title>Suche &#x2013; Sample Site</title>")]
    [Arguments("de-AT", "<title>Suche &#x2013; Sample Site</title>")]
    [Arguments("en", "<title>Search &#x2013; Sample Site</title>")]
    [Arguments("en-US", "<title>Search &#x2013; Sample Site</title>")]
    [Arguments("xx", "<title>Search &#x2013; Sample Site</title>")]
    public async Task SearchPage_TitleFollowsTheLanguage(string language, string expected)
    {
        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), Layout(language, HeadPageKind.Search));

        _ = await Assert.That(html).Contains(expected);
    }

    [Test]
    public async Task OtherPageKinds_KeepThePageTitle()
    {
        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), Layout("de", HeadPageKind.Page));

        _ = await Assert.That(html).Contains("<title>Search &#x2013; Sample Site</title>");
    }
}
