namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Markdown.Directives;

public class DirectiveExpansionTests
{
    [Test]
    public async Task Expand_NoteDirective_RendersThemeComponent(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();
        var html = await host.RenderAsync(":::note{kind=\"warning\"}\nBe **careful**.\n:::", cancellationToken);
        var registry = host.Services.GetRequiredService<DirectiveRegistry>();
        var placeholder = DirectivePlaceholders.Enumerate(html).Single();
        var bound = registry.Resolve(placeholder)!;

        await using var renderer = new HtmlRenderer(host.Services, host.Services.GetRequiredService<ILoggerFactory>());
        var output = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = await renderer.RenderComponentAsync<TestNote>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { ["Model"] = bound.Model })
            );
            return component.ToHtmlString();
        });

        _ = await Verify(output, "html");
    }
}
