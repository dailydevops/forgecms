namespace NetEvolve.ForgeCMS.Tests.Unit.Templates;

using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;

public class NestedSlotTests
{
    internal static readonly SiteLayoutModel Layout = new(
        "Page",
        "Site",
        "en-US",
        b => b.AddContent(0, "body"),
        new HeaderModel("Site", new NavigationModel([])),
        new SidebarModel(new NavigationModel([new NavigationItem("A", new Uri("/a", UriKind.Relative))])),
        new FooterModel("Site", new NavigationModel([]))
    );

    private static void RegisterAll(IForgeTemplateRegistry r) =>
        r.Use<PageLayout, A>()
            .Use<PostLayout, B>()
            .Use<PostList, C>()
            .Use<PostCard, DefaultCard>()
            .Use<Navigation, TextNavigation>()
            .Use<Header, TextHeader>()
            .Use<Footer, TextFooter>()
            .Use<Sidebar, TextSidebar>()
            .Use<NotFound, G>()
            .Use<ThemeToggle, H>()
            .Use<NoteDirective, I>()
            .Use<SiteLayout, NestedLayout>();

    private static async Task<string> RenderAsync(Action<IForgeCmsBuilder>? configure = null)
    {
        var services = new ServiceCollection().AddLogging();
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        _ = services.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(RegisterAll));
        configure?.Invoke(builder);
        using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<LayoutHost>()).ToHtmlString()
        );
    }

    [Test]
    public async Task Render_ThemeLayout_PlacesNestedSlotsInItsOwnOrder() =>
        await Assert.That(await RenderAsync()).IsEqualTo("<main>body</main>[footer:Site][header:Site][sidebar:1]");

    [Test]
    public async Task Render_ReplacedNestedSlot_WinsOverThemeComponent() =>
        await Assert
            .That(await RenderAsync(b => b.ReplaceTemplate<Header, ReplacementHeader>()))
            .IsEqualTo("<main>body</main>[footer:Site][replaced-header:Site][sidebar:1]");
}
