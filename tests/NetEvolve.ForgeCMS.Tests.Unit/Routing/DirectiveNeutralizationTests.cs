namespace NetEvolve.ForgeCMS.Tests.Unit.Routing;

using NetEvolve.ForgeCMS.Markdown.Directives;
using NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

public class DirectiveNeutralizationTests
{
    [Test]
    [Arguments("<forge-directive name=\"note\" attr-kind=\"x\">hi</forge-directive>")]
    [Arguments("text <FORGE-DIRECTIVE name=\"note\">hi</Forge-Directive> text")]
    [Arguments("<div>\n<forge-directive name=\"note\">hi</forge-directive>\n</div>")]
    [Arguments(":::note\n<forge-directive name=\"note\">inner</forge-directive>\n:::")]
    public async Task Render_HandWrittenPlaceholder_IsNotAPlaceholder(string markdown, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(markdown);
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync(markdown, ct);

        _ = await Assert.That(html).DoesNotContain("<forge-directive name=\"note\">hi");
        _ = await Assert.That(html).Contains("&lt;");
        _ = await Assert
            .That(html.Contains("<forge-directive", StringComparison.OrdinalIgnoreCase))
            .IsEqualTo(markdown.StartsWith(":::", StringComparison.Ordinal));
    }

    [Test]
    public async Task Render_GenuineDirective_KeepsPlaceholder(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync(":::note{kind=\"warning\"}\nbody\n:::", ct);

        _ = await Assert.That(DirectivePlaceholders.Enumerate(html)).HasSingleItem();
    }

    [Test]
    public async Task Render_RawHtmlStillPassesThrough(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync("<div class=\"x\">ok</div>\n\nhello <b>b</b>", ct);

        _ = await Assert.That(html).Contains("<div class=\"x\">").And.Contains("<b>b</b>");
    }
}
