namespace ForgeThemeProject;

using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// The theme: one component for each required slot, plus the optional slots of the authors, terms, reading aids,
/// language switcher and search. Register it with <c>AddForgeCmsTheme&lt;SiteTheme&gt;()</c>.
/// The host does not start when a required slot has no component.
/// </summary>
public sealed class SiteTheme : IForgeTheme
{
    /// <inheritdoc />
    public ColorModes SupportedColorModes => ColorModes.Light;

    /// <inheritdoc />
    public void Configure(IForgeTemplateRegistry templates)
    {
        ArgumentNullException.ThrowIfNull(templates);
        _ = templates
            .Use<SiteLayout, SiteLayoutComponent>()
            .Use<PageLayout, PageLayoutComponent>()
            .Use<PostLayout, PostLayoutComponent>()
            .Use<PostList, PostListComponent>()
            .Use<PostCard, PostCardComponent>()
            .Use<Navigation, NavigationComponent>()
            .Use<Header, HeaderComponent>()
            .Use<Footer, FooterComponent>()
            .Use<Sidebar, SidebarComponent>()
            .Use<NotFound, NotFoundComponent>()
            .Use<ThemeToggle, ThemeToggleComponent>()
            .Use<NoteDirective, NoteComponent>()
            .Use<LanguageSwitcher, LanguageSwitcherComponent>()
            .Use<SearchForm, SearchFormComponent>()
            .Use<SearchResults, SearchResultsComponent>()
            .Use<AuthorBox, AuthorBoxComponent>()
            .Use<AuthorPage, AuthorPageComponent>()
            .Use<AuthorOverview, AuthorOverviewComponent>()
            .Use<TermOverview, TermOverviewComponent>()
            .Use<PageToc, PageTocComponent>()
            .Use<ReadingTime, ReadingTimeComponent>()
            .Use<RelatedPosts, RelatedPostsComponent>()
            .Use<SeriesNavigation, SeriesNavigationComponent>()
            .Use<PostNavigation, PostNavigationComponent>();
    }
}
