namespace NetEvolve.ForgeCMS.Theme.Standard;

using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>The default ForgeCMS theme: plain CSS, light and dark mode, no third-party requests.</summary>
public sealed class DefaultTheme : IForgeTheme, IPlacementProvider
{
    /// <summary>The color modes this theme ships; the layout and toggle components follow this value.</summary>
    internal const ColorModes Modes = ColorModes.Both;

    /// <summary>The base path of the theme's static assets.</summary>
    internal const string Assets = "/_content/NetEvolve.ForgeCMS.Theme.Default";

    /// <inheritdoc />
    public ColorModes SupportedColorModes => Modes;

    /// <summary>Gets the placements of the theme's image slots: post card, post hero (post layout) and author avatar (author box and page).</summary>
    /// <returns>The placements.</returns>
    public IEnumerable<Placement> GetPlacements()
    {
        yield return new Placement("author-avatar", new AspectRatio(1, 1), [64, 96, 128, 192]);
        yield return new Placement("post-card", new AspectRatio(16, 9), [320, 480, 640, 960]);
        yield return new Placement("post-hero", new AspectRatio(21, 9), [640, 960, 1280, 1920]);
    }

    /// <inheritdoc />
    public void Configure(IForgeTemplateRegistry templates)
    {
        ArgumentNullException.ThrowIfNull(templates);
        _ = templates
            .Use<SiteLayout, DefaultSiteLayout>()
            .Use<PageLayout, DefaultPageLayout>()
            .Use<PostLayout, DefaultPostLayout>()
            .Use<PostList, DefaultPostList>()
            .Use<PostCard, DefaultPostCard>()
            .Use<Navigation, DefaultNavigation>()
            .Use<Header, DefaultHeader>()
            .Use<Footer, DefaultFooter>()
            .Use<Sidebar, DefaultSidebar>()
            .Use<NotFound, DefaultNotFound>()
            .Use<ThemeToggle, DefaultThemeToggle>()
            .Use<NoteDirective, DefaultNoteDirective>()
            .Use<AuthorBox, DefaultAuthorBox>()
            .Use<AuthorPage, DefaultAuthorPage>()
            .Use<PageToc, DefaultPageToc>()
            .Use<ReadingTime, DefaultReadingTime>()
            .Use<RelatedPosts, DefaultRelatedPosts>()
            .Use<SeriesNavigation, DefaultSeriesNavigation>()
            .Use<PostNavigation, DefaultPostNavigation>()
            .Use<LanguageSwitcher, DefaultLanguageSwitcher>()
            .Use<SearchForm, DefaultSearchForm>()
            .Use<SearchResults, DefaultSearchResults>()
            .Use<TermOverview, DefaultTermOverview>()
            .Use<AuthorOverview, DefaultAuthorOverview>();
    }
}
