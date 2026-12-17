namespace NetEvolve.ForgeCMS.Tests.Unit.Theming;

using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Templates;

public sealed class TestTheme : IForgeTheme
{
    public ColorModes SupportedColorModes => ColorModes.Dark;

    public void Configure(IForgeTemplateRegistry templates)
    {
        ArgumentNullException.ThrowIfNull(templates);
        _ = templates
            .Use<PageLayout, A>()
            .Use<PostLayout, B>()
            .Use<PostList, C>()
            .Use<PostCard, DefaultCard>()
            .Use<Navigation, D>()
            .Use<Header, E>()
            .Use<Footer, F>()
            .Use<Sidebar, K>()
            .Use<NotFound, G>()
            .Use<ThemeToggle, H>()
            .Use<NoteDirective, I>()
            .Use<SiteLayout, J>();
    }
}
