namespace NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A minimal theme without styles or files.</summary>
public sealed class TestTheme : IForgeTheme
{
    /// <inheritdoc/>
    public ColorModes SupportedColorModes => ColorModes.Light;

    /// <inheritdoc/>
    public void Configure(IForgeTemplateRegistry templates)
    {
        ArgumentNullException.ThrowIfNull(templates);
        _ = templates
            .Use<SiteLayout, TestSiteLayout>()
            .Use<Header, TestHeader>()
            .Use<Footer, TestFooter>()
            .Use<Sidebar, TestSidebar>()
            .Use<Navigation, TestNavigation>()
            .Use<PageLayout, TestPageLayout>()
            .Use<PostLayout, TestPostLayout>()
            .Use<PostList, TestPostList>()
            .Use<PostCard, TestPostCard>()
            .Use<NotFound, TestNotFound>()
            .Use<ThemeToggle, TestThemeToggle>()
            .Use<NoteDirective, TestNoteDirective>();
    }
}
