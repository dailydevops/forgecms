namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Templates;

using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public class ContractDefaultsTests
{
    private static readonly RenderFragment Fragment = _ => { };

    [Test]
    public async Task PostModel_PositionalConstruction_HasEmptyAids()
    {
        var model = new PostModel("T", null, Fragment);

        _ = await Assert.That(model.Aids).IsNotNull();
        _ = await Assert.That(model.Aids.Toc).IsNull();
        _ = await Assert.That(model.Aids.ReadingTime).IsNull();
        _ = await Assert.That(model.Aids.RelatedPosts).IsNull();
        _ = await Assert.That(model.Aids.Series).IsNull();
        _ = await Assert.That(model.Aids.Navigation).IsNull();
    }

    [Test]
    public async Task PostModel_PositionalConstruction_HasDefaultsForNewMembers()
    {
        var model = new PostModel("T", null, Fragment);

        _ = await Assert.That(model.Url).IsNull();
        _ = await Assert.That(model.Tags).IsEmpty();
        _ = await Assert.That(model.Categories).IsEmpty();
        _ = await Assert.That(model.Authors).IsEmpty();
        _ = await Assert.That(model.Comments).IsNull();
    }

    [Test]
    public async Task PostModel_NewMembers_CanBeSet()
    {
        var url = new Uri("/posts/a/", UriKind.Relative);
        var tag = new TermItem("a", new Uri("/tags/a/", UriKind.Relative));
        var author = new AuthorProfile("N", new Uri("/authors/n/", UriKind.Relative));
        var comments = new CommentsModel(new Uri("https://example.org/posts/a/"), "T", "en");
        var model = new PostModel("T", null, Fragment)
        {
            Url = url,
            Tags = [tag],
            Categories = [tag],
            Authors = [author],
            Comments = comments,
        };

        _ = await Assert.That(model.Url).IsEqualTo(url);
        _ = await Assert.That(model.Tags).Contains(tag);
        _ = await Assert.That(model.Categories).Contains(tag);
        _ = await Assert.That(new AuthorBoxModel(model.Authors).Authors).Contains(author);
        _ = await Assert.That(model.Comments).IsEqualTo(comments);
    }

    [Test]
    public async Task SiteLayoutModel_LanguageSwitcher_DefaultsToNullAndCanBeSet()
    {
        var nav = new NavigationModel([]);
        var model = new SiteLayoutModel(
            "P",
            "S",
            "en",
            Fragment,
            new HeaderModel("S", nav),
            new SidebarModel(nav),
            new FooterModel("S", nav)
        );
        var switcher = new LanguageSwitcherModel([
            new LanguageLink("en", "English", new Uri("/", UriKind.Relative), true),
        ]);

        _ = await Assert.That(model.LanguageSwitcher).IsNull();
        _ = await Assert.That((model with { LanguageSwitcher = switcher }).LanguageSwitcher).IsEqualTo(switcher);
    }

    [Test]
    public async Task SiteLayoutModel_Search_DefaultsToNullAndCanBeSet()
    {
        var nav = new NavigationModel([]);
        var model = new SiteLayoutModel(
            "P",
            "S",
            "en",
            Fragment,
            new HeaderModel("S", nav),
            new SidebarModel(nav),
            new FooterModel("S", nav)
        );
        var form = new SearchFormModel("/search", "forge");

        _ = await Assert.That(model.Search).IsNull();
        _ = await Assert.That((model with { Search = form }).Search).IsEqualTo(form);
        _ = await Assert.That(form.ParameterName).IsEqualTo("q");
    }

    [Test]
    public async Task PageModel_PositionalConstruction_HasNoToc() =>
        _ = await Assert.That(new PageModel("T", Fragment).Toc).IsNull();

    [Test]
    public async Task SiteLayoutModel_PositionalConstruction_HasEmptyHead()
    {
        var nav = new NavigationModel([]);
        var model = new SiteLayoutModel(
            "P",
            "S",
            "en",
            Fragment,
            new HeaderModel("S", nav),
            new SidebarModel(nav),
            new FooterModel("S", nav)
        );

        _ = await Assert.That(model.Head).IsNotNull();
        _ = await Assert.That(model.Head.CanonicalUrl).IsNull();
        _ = await Assert.That(model.Head.Description).IsNull();
        _ = await Assert.That(model.Head.Alternates).IsEmpty();
        _ = await Assert.That(model.Head.Feeds).IsEmpty();
        _ = await Assert.That(model.Head.Breadcrumbs).IsEmpty();
        _ = await Assert.That(model.Head.Published).IsNull();
        _ = await Assert.That(model.Head.Authors).IsEmpty();
        _ = await Assert.That(model.IsPreview).IsFalse();
    }

    [Test]
    public async Task PostAndSiteLayout_InitProperties_CanBeSet()
    {
        var toc = new PageTocModel([new TocEntry("a", "A", 2)]);
        var post = new PostModel("T", null, Fragment) { Aids = new ReadingAidsModel { Toc = toc } };
        var page = new PageModel("T", Fragment) { Toc = toc };

        _ = await Assert.That(post.Aids.Toc).IsEqualTo(toc);
        _ = await Assert.That(page.Toc).IsEqualTo(toc);
    }

    [Test]
    public async Task EveryOptionalSlot_DerivesFromForgeTemplate()
    {
        var marked = typeof(OptionalSlotAttribute)
            .Assembly.GetExportedTypes()
            .Where(t => t.IsDefined(typeof(OptionalSlotAttribute), inherit: false))
            .ToList();

        _ = await Assert.That(marked).IsNotEmpty();
        foreach (var type in marked)
        {
            _ = await Assert.That(type.IsAbstract).IsTrue();
            _ = await Assert
                .That(
                    type.BaseType is { IsGenericType: true } b
                        && b.GetGenericTypeDefinition() == typeof(ForgeTemplate<>)
                )
                .IsTrue();
        }
    }

    [Test]
    public async Task MilestoneOneSlots_AreNotOptional()
    {
        Type[] required =
        [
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
        ];

        foreach (var type in required)
        {
            _ = await Assert.That(type.IsDefined(typeof(OptionalSlotAttribute), inherit: false)).IsFalse();
        }
    }

    [Test]
    public async Task ReadingTimeModel_RejectsMinutesBelowOne()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => _ = new ReadingTimeModel(0, 10));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => _ = new ReadingTimeModel(1, 10) with { Minutes = 0 });
        _ = await Assert.That(new ReadingTimeModel(1, 0).Minutes).IsEqualTo(1);
    }

    [Test]
    [Arguments(0)]
    [Arguments(7)]
    [Arguments(-1)]
    public async Task TocEntry_RejectsLevelOutsideOneToSix(int level)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => _ = new TocEntry("a", "A", level));
        _ = await Assert.That((new TocEntry("a", "A", 1) with { Level = 6 }).Level).IsEqualTo(6);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => _ = new TocEntry("a", "A", 1) with { Level = level });
    }
}
