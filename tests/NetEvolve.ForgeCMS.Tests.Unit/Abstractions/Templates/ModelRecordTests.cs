namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Templates;

using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public class ModelRecordTests
{
    private static readonly Uri Url = new("https://example.test/a", UriKind.Absolute);
    private static readonly DateTimeOffset Date = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly RenderFragment Fragment = _ => { };

    [Test]
    public async Task FooterModel_KeepsValues()
    {
        var navigation = new NavigationModel([]);
        var model = new FooterModel("Site", navigation);

        _ = await Assert.That(model.SiteTitle).IsEqualTo("Site");
        _ = await Assert.That(model.Navigation).IsEqualTo(navigation);
    }

    [Test]
    public async Task HeaderModel_KeepsValues()
    {
        var navigation = new NavigationModel([]);
        var model = new HeaderModel("Site", navigation);

        _ = await Assert.That(model.SiteTitle).IsEqualTo("Site");
        _ = await Assert.That(model.Navigation).IsEqualTo(navigation);
    }

    [Test]
    public async Task SidebarModel_KeepsNavigation()
    {
        var navigation = new NavigationModel([]);

        _ = await Assert.That(new SidebarModel(navigation).Navigation).IsEqualTo(navigation);
    }

    [Test]
    public async Task NavigationItem_KeepsValues()
    {
        var item = new NavigationItem("Home", Url);

        _ = await Assert.That(item.Title).IsEqualTo("Home");
        _ = await Assert.That(item.Url).IsEqualTo(Url);
    }

    [Test]
    public async Task NavigationItem_UsesValueEquality() =>
        await Assert.That(new NavigationItem("Home", Url)).IsEqualTo(new NavigationItem("Home", Url));

    [Test]
    public async Task NavigationModel_KeepsItems()
    {
        var items = new[] { new NavigationItem("Home", Url) };

        _ = await Assert.That(new NavigationModel(items).Items).IsEquivalentTo(items);
    }

    [Test]
    public async Task NotFoundModel_KeepsRequestedPath() =>
        await Assert.That(new NotFoundModel("/missing").RequestedPath).IsEqualTo("/missing");

    [Test]
    public async Task NoteModel_KeepsValues()
    {
        var model = new NoteModel("warning", Fragment);

        _ = await Assert.That(model.Kind).IsEqualTo("warning");
        _ = await Assert.That(model.Content).IsEqualTo(Fragment);
    }

    [Test]
    public async Task PageModel_KeepsValues()
    {
        var model = new PageModel("Title", Fragment);

        _ = await Assert.That(model.Title).IsEqualTo("Title");
        _ = await Assert.That(model.Content).IsEqualTo(Fragment);
    }

    [Test]
    public async Task SiteLayoutModel_IsPreview_DefaultsToFalseAndKeepsSetValue()
    {
        var header = new HeaderModel("Site", new NavigationModel([]));
        var sidebar = new SidebarModel(new NavigationModel([]));
        var footer = new FooterModel("Site", new NavigationModel([]));
        var plain = new SiteLayoutModel("Page", "Site", "de", Fragment, header, sidebar, footer);
        var preview = new SiteLayoutModel("Page", "Site", "de", Fragment, header, sidebar, footer) { IsPreview = true };

        _ = await Assert.That(plain.IsPreview).IsFalse();
        _ = await Assert.That(preview.IsPreview).IsTrue();
    }

    [Test]
    public async Task SiteLayoutModel_KeepsValues()
    {
        var model = new SiteLayoutModel(
            "Page",
            "Site",
            "de",
            Fragment,
            new HeaderModel("Site", new NavigationModel([])),
            new SidebarModel(new NavigationModel([])),
            new FooterModel("Site", new NavigationModel([]))
        );

        _ = await Assert.That(model.PageTitle).IsEqualTo("Page");
        _ = await Assert.That(model.SiteTitle).IsEqualTo("Site");
        _ = await Assert.That(model.Language).IsEqualTo("de");
        _ = await Assert.That(model.Content).IsEqualTo(Fragment);
        _ = await Assert.That(model.Header.SiteTitle).IsEqualTo("Site");
        _ = await Assert.That(model.Sidebar.Navigation.Items).IsEmpty();
        _ = await Assert.That(model.Footer.SiteTitle).IsEqualTo("Site");
    }

    [Test]
    public async Task PostCardModel_KeepsValues()
    {
        var model = new PostCardModel(Url, "Title", Date, "Summary");

        _ = await Assert.That(model.Url).IsEqualTo(Url);
        _ = await Assert.That(model.Title).IsEqualTo("Title");
        _ = await Assert.That(model.Date).IsEqualTo(Date);
        _ = await Assert.That(model.Summary).IsEqualTo("Summary");
    }

    [Test]
    public async Task PostListModel_KeepsValues()
    {
        var posts = new[] { new PostCardModel(Url, "Title", Date, "Summary") };
        var model = new PostListModel("List", posts, 2, 5);

        _ = await Assert.That(model.Title).IsEqualTo("List");
        _ = await Assert.That(model.Posts).IsEquivalentTo(posts);
        _ = await Assert.That(model.Page).IsEqualTo(2);
        _ = await Assert.That(model.PageCount).IsEqualTo(5);
    }

    [Test]
    public async Task PostListModel_PagingAddressesDefaultToNull()
    {
        var model = new PostListModel("List", [], 1, 1);

        _ = await Assert.That(model.PreviousPageUrl).IsNull();
        _ = await Assert.That(model.NextPageUrl).IsNull();
    }

    [Test]
    public async Task PostListModel_KeepsPagingAddresses()
    {
        var previous = new Uri("/blog/page/1", UriKind.Relative);
        var next = new Uri("/blog/page/3", UriKind.Relative);
        var model = new PostListModel("List", [], 2, 3, previous, next);

        _ = await Assert.That(model.PreviousPageUrl).IsEqualTo(previous);
        _ = await Assert.That(model.NextPageUrl).IsEqualTo(next);
    }

    [Test]
    public async Task PostListModel_FirstPageHasNoPreviousAndLastPageHasNoNext()
    {
        var next = new Uri("/blog/page/2", UriKind.Relative);
        var previous = new Uri("/blog/page/1", UriKind.Relative);
        var first = new PostListModel("List", [], 1, 2, NextPageUrl: next);
        var last = new PostListModel("List", [], 2, 2, PreviousPageUrl: previous);

        _ = await Assert.That(first.PreviousPageUrl).IsNull();
        _ = await Assert.That(first.NextPageUrl).IsEqualTo(next);
        _ = await Assert.That(last.NextPageUrl).IsNull();
        _ = await Assert.That(last.PreviousPageUrl).IsEqualTo(previous);
    }

    [Test]
    public async Task PostListModel_IntroDefaultsToNullAndIsKept()
    {
        _ = await Assert.That(new PostListModel("List", [], 1, 1).Intro).IsNull();
        _ = await Assert.That(new PostListModel("List", [], 1, 1, Intro: Fragment).Intro).IsEqualTo(Fragment);
    }

    [Test]
    public async Task PostModel_DateIsOptional() =>
        await Assert.That(new PostModel("Title", null, Fragment).Date).IsNull();

    [Test]
    public async Task PostCardModel_DateIsOptional() =>
        await Assert.That(new PostCardModel(Url, "Title", null, "Summary").Date).IsNull();

    [Test]
    public async Task PostModel_KeepsValues()
    {
        var model = new PostModel("Title", Date, Fragment);

        _ = await Assert.That(model.Title).IsEqualTo("Title");
        _ = await Assert.That(model.Date).IsEqualTo(Date);
        _ = await Assert.That(model.Content).IsEqualTo(Fragment);
    }

    [Test]
    public async Task ThemeToggleModel_KeepsColorModes() =>
        await Assert.That(new ThemeToggleModel(ColorModes.Both).SupportedColorModes).IsEqualTo(ColorModes.Both);

    [Test]
    public async Task Models_AreForgeModels() =>
        await Assert.That(new SidebarModel(new NavigationModel([]))).IsAssignableTo<ForgeModel>();
}
