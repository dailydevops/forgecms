namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Bunit;
using NetEvolve.ForgeCMS.Admin.Content;

public class ContentOverviewPageTests
{
    [Test]
    public async Task Render_ListsCollectionsWithLinks()
    {
        using var host = new ContentTestHost();

        var cut = host.Context.Render<ContentOverviewPage>();

        _ = await Assert.That(cut.Find("li a").GetAttribute("href")).IsEqualTo("http://localhost/content/blog");
    }

    [Test]
    public async Task Nav_LinksToContent()
    {
        using var host = new ContentTestHost();

        var cut = host.Context.Render<ContentNav>();

        _ = await Assert.That(cut.Find("a").GetAttribute("href")).IsEqualTo("http://localhost/content");
    }
}
