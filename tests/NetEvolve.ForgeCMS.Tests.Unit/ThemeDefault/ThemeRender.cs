namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

internal static class ThemeRender
{
    internal static readonly string ProjectDirectory = FindProjectDirectory();

    internal static async Task<string> SlotAsync(
        Type slot,
        ForgeModel model,
        Action<IServiceCollection>? configure = null
    )
    {
        var services = new ServiceCollection().AddLogging();
        _ = services.AddForgeCms().UseTempAuditDirectory().AddForgeCmsTheme<DefaultTheme>();
        configure?.Invoke(services);
        using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<ForgeTemplate>(
                    ParameterView.FromDictionary(new Dictionary<string, object?> { ["Slot"] = slot, ["Model"] = model })
                )
            ).ToHtmlString()
        );
    }

    /// <summary>Renders a slot below the cascade the layout provides, here for a given language.</summary>
    internal static async Task<string> SlotInAsync(string language, Type slot, ForgeModel model)
    {
        var services = new ServiceCollection().AddLogging();
        _ = services.AddForgeCms().UseTempAuditDirectory().AddForgeCmsTheme<DefaultTheme>();
        using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        RenderFragment child = b =>
        {
            b.OpenComponent<ForgeTemplate>(0);
            b.AddAttribute(1, nameof(ForgeTemplate.Slot), slot);
            b.AddAttribute(2, nameof(ForgeTemplate.Model), model);
            b.CloseComponent();
        };
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<CascadingValue<ThemeTexts>>(
                    ParameterView.FromDictionary(
                        new Dictionary<string, object?>
                        {
                            ["Value"] = ThemeTexts.For(language),
                            ["ChildContent"] = child,
                        }
                    )
                )
            ).ToHtmlString()
        );
    }

    internal static async Task<string> ComponentAsync<TComponent>(Dictionary<string, object?> parameters)
        where TComponent : IComponent
    {
        var services = new ServiceCollection().AddLogging();
        _ = services.AddForgeCms().UseTempAuditDirectory().AddForgeCmsTheme<DefaultTheme>();
        using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<TComponent>(ParameterView.FromDictionary(parameters))).ToHtmlString()
        );
    }

    internal static RenderFragment Text(string text) => b => b.AddContent(0, text);

    internal static NavigationModel Nav(params (string Title, string Url)[] items) =>
        new([.. items.Select(i => new NavigationItem(i.Title, new Uri(i.Url, UriKind.RelativeOrAbsolute)))]);

    internal static SiteLayoutModel Layout(
        string pageTitle = "About",
        string siteTitle = "Sample Site",
        RenderFragment? content = null
    ) =>
        new(
            pageTitle,
            siteTitle,
            "en-US",
            content ?? Text("Hello"),
            new HeaderModel(siteTitle, Nav(("Posts", "/posts"))),
            new SidebarModel(Nav(("Docs", "/docs"))),
            new FooterModel(siteTitle, Nav(("Legal", "/legal")))
        );

    private static string FindProjectDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (
            dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "NetEvolve.ForgeCMS.Theme.Default"))
        )
        {
            dir = dir.Parent;
        }
        return Path.Combine(dir!.FullName, "src", "NetEvolve.ForgeCMS.Theme.Default");
    }
}
