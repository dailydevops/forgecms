namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;

public class RouteResolutionTests
{
    private static readonly Dictionary<string, object?> Empty = [];

    [Test]
    public async Task Results_AreRouteResolutions_AndKeepTheirValues()
    {
        var id = ContentId.New();
        var section = new RouteSection(new ContentPath("p/docs/_index.md"), Empty, "intro");
        RouteResolution[] all =
        [
            new PageRoute(new ContentPath("p/a.md"), id, "p", Empty, true, section),
            new SectionOverviewRoute("p", new ContentPath("p/docs"), "Docs", section),
            new PageAssetRoute(new AssetPath("p/a/x.png"), true),
            RouteNotFound.Instance,
        ];

        var page = (PageRoute)all[0];
        _ = await Assert.That(page.Id).IsEqualTo(id);
        _ = await Assert.That(page.IsDraft).IsTrue();
        _ = await Assert.That(page.Section!.Body).IsEqualTo("intro");
        var overview = (SectionOverviewRoute)all[1];
        _ = await Assert.That(overview.Folder.Value).IsEqualTo("p/docs");
        _ = await Assert.That(overview.Title).IsEqualTo("Docs");
        var asset = (PageAssetRoute)all[2];
        _ = await Assert.That(asset.Path.Value).IsEqualTo("p/a/x.png");
        _ = await Assert.That(all[3]).IsEqualTo(new RouteNotFound());
    }

    [Test]
    public async Task ContentQuery_FolderDefaultsToNull_AndKeepsThePositionalConstruction()
    {
        var plain = new ContentQuery("docs", 10, true, null, 2);
        var folder = new ContentQuery("docs", 10, Folder: new ContentPath("docs/guide"));

        _ = await Assert.That(plain.Folder).IsNull();
        _ = await Assert.That(plain.Page).IsEqualTo(2);
        _ = await Assert.That(folder.Folder).IsEqualTo(new ContentPath("docs/guide"));
    }
}
