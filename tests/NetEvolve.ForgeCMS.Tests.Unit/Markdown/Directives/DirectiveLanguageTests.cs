namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Markdown.Directives;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

public class DirectiveLanguageTests
{
    private static DirectivePlaceholder Placeholder(string name) =>
        new(name, new Dictionary<string, string>(StringComparer.Ordinal) { ["title"] = "T" }, "<b>inner</b>", 0, 0);

    private static DirectiveTestHost Host() =>
        new(configure: b =>
            b.AddForgeCmsTheme<DefaultTheme>()
                .AddDirective<LanguageSlot>("langslot")
                .ReplaceTemplate<LanguageSlot, LanguageComponent>()
        );

    [Test]
    public async Task Resolve_WithLanguage_SetsTheLanguageProperty(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = Host();
        var registry = host.Services.GetRequiredService<DirectiveRegistry>();

        var model = (LanguageModel)registry.Resolve(Placeholder("langslot"), null, "de")!.Model;

        _ = await Assert.That(model.Title).IsEqualTo("T");
        _ = await Assert.That(model.Language).IsEqualTo("de");
    }

    [Test]
    public async Task Resolve_PublicOverload_LeavesTheLanguageNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = Host();
        var registry = host.Services.GetRequiredService<DirectiveRegistry>();

        var model = (LanguageModel)registry.Resolve(Placeholder("langslot"))!.Model;

        _ = await Assert.That(model.Language).IsNull();
    }

    [Test]
    public async Task Resolve_ModelWithoutLanguageProperty_StillBinds(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();
        var registry = host.Services.GetRequiredService<DirectiveRegistry>();

        var bound = registry.Resolve(
            new DirectivePlaceholder("note", new Dictionary<string, string>(), "x", 0, 0),
            null,
            "de"
        );

        _ = await Assert.That(bound).IsNotNull();
    }

    [Test]
    public async Task Expander_PassesThePageLanguageToTheDirectiveModel(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = Host();
        var registry = host.Services.GetRequiredService<DirectiveRegistry>();
        var markup = await host.RenderAsync(":::langslot{title=\"T\"}\nbody\n:::", cancellationToken);
        var expander = new FragmentExpander(registry, NullLogger.Instance, "de");

        await using var renderer = new HtmlRenderer(host.Services, host.Services.GetRequiredService<ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<CascadingValue<int>>(
                    ParameterView.FromDictionary(
                        new Dictionary<string, object?> { ["Value"] = 0, ["ChildContent"] = expander.Expand(markup) }
                    )
                )
            ).ToHtmlString()
        );

        _ = await Assert.That(html).Contains("<i>T|de</i>");
    }

    [Test]
    public async Task Expander_RenderedTwice_CountsEachDirectiveOnce(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = Host();
        var registry = host.Services.GetRequiredService<DirectiveRegistry>();
        var body = string.Join("\n\n", Enumerable.Repeat(":::langslot{title=\"T\"}\nbody\n:::", 200));
        var markup = await host.RenderAsync(body, cancellationToken);
        var fragment = new FragmentExpander(registry, NullLogger.Instance, "de").Expand(markup);
        RenderFragment twice = builder =>
        {
            builder.AddContent(0, fragment);
            builder.AddContent(1, fragment);
        };

        await using var renderer = new HtmlRenderer(host.Services, host.Services.GetRequiredService<ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<CascadingValue<int>>(
                    ParameterView.FromDictionary(
                        new Dictionary<string, object?> { ["Value"] = 0, ["ChildContent"] = twice }
                    )
                )
            ).ToHtmlString()
        );

        _ = await Assert.That(html.Split("<i>T|de</i>").Length - 1).IsEqualTo(400);
    }
}
