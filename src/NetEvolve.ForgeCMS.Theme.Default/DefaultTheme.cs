namespace NetEvolve.ForgeCMS.Theme.Standard;

using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>The default ForgeCMS theme: plain CSS, light and dark mode, no third-party requests.</summary>
public sealed class DefaultTheme : IForgeTheme
{
    /// <summary>The color modes this theme ships; the layout and toggle components follow this value.</summary>
    internal const ColorModes Modes = ColorModes.Both;

    /// <summary>The base path of the theme's static assets.</summary>
    internal const string Assets = "/_content/NetEvolve.ForgeCMS.Theme.Default";

    /// <inheritdoc />
    public ColorModes SupportedColorModes => Modes;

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
