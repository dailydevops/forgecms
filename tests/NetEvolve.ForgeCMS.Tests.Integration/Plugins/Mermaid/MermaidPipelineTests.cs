namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins.Mermaid;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.Plugins.Diagrams.Mermaid;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.ForgeCMS.Theme.Standard;

/// <summary>The Mermaid plugin through the real pipeline: the fenced block stays readable source and the page loads the loader only.</summary>
public class MermaidPipelineTests
{
    private const string Fence = "```mermaid\nflowchart LR\n  A --> B\n```";

    private static Task<RoutingHost> StartAsync(CancellationToken ct) =>
        LocalizedSite.StartAsync(
            ct,
            pages: [.. LocalizedSite.Pages(), new SeedPage("pages/diagram.md", "Diagram", Fence)],
            services: s =>
            {
                _ = s.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(new DefaultTheme().Configure));
                _ = new ForgeCmsBuilder(s).AddMermaid();
            }
        );

    [Test]
    public async Task Page_WithAFence_KeepsTheSourceReadable_AndNeverNamesMermaidJs(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/diagram", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert
            .That(response.Body)
            .Contains("<pre class=\"mermaid\">flowchart LR\n  A --> B\n</pre>")
            .And.Contains(
                "<script src=\"/_content/NetEvolve.ForgeCMS.Plugins.Diagrams.Mermaid/mermaid-loader.js\" defer></script>"
            );
        _ = await Assert.That(response.Body).DoesNotContain("mermaid.min.js");
    }

    [Test]
    public async Task Page_WithoutAFence_HasNoMermaidBlock_AndNoDiagramMarkup(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).DoesNotContain("class=\"mermaid\"").And.DoesNotContain("mermaid.min.js");
    }
}
