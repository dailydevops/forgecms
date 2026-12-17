namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

using NetEvolve.ForgeCMS.Markdown.Directives;

public class DirectiveSecurityTests
{
    [Test]
    public async Task Render_RawHtmlInDirective_IsEscapedWhenHtmlDisabled(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost(disableHtml: true);

        var html = await host.RenderAsync(
            ":::note\n<script>alert(1)</script>\n\n<img src=x onerror=y>\n:::",
            cancellationToken
        );

        _ = await Assert.That(html).DoesNotContain("<script");
        _ = await Assert.That(html).DoesNotContain("<img");
        _ = await Assert.That(html).Contains("&lt;script&gt;");
    }

    [Test]
    public async Task Render_ForgedPlaceholderHtml_IsEscapedWhenHtmlDisabled(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost(disableHtml: true);

        var html = await host.RenderAsync("<forge-directive name=\"note\"></forge-directive>", cancellationToken);

        _ = await Assert.That(DirectivePlaceholders.Enumerate(html)).IsEmpty();
    }

    [Test]
    public async Task Render_DangerousLinkInDirective_IsNeutralized(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync(
            ":::note\n[x](javascript:alert(1)) <javascript:alert(2)>\n:::",
            cancellationToken
        );

        _ = await Assert.That(html).DoesNotContain("javascript:");
        _ = await Assert.That(html).Contains("href=\"#\"");
    }

    [Test]
    public async Task Render_HostileAttributeValue_StaysInert(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync("::note{kind='\"><script>x</script> a&b'}", cancellationToken);

        _ = await Assert.That(html).DoesNotContain("<script");
        var placeholder = DirectivePlaceholders.Enumerate(html).Single();
        _ = await Assert.That(placeholder.Attributes["kind"]).IsEqualTo("\"><script>x</script> a&b");
    }

    [Test]
    public async Task Render_QuotesAndBracketsInAttribute_RoundTrip(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync("::note{kind='a\"b<c>d&e'}", cancellationToken);

        _ = await Assert
            .That(html)
            .IsEqualTo("<forge-directive name=\"note\" attr-kind=\"a&quot;b&lt;c&gt;d&amp;e\"></forge-directive>\n");
        _ = await Assert
            .That(DirectivePlaceholders.Enumerate(html).Single().Attributes["kind"])
            .IsEqualTo("a\"b<c>d&e");
    }
}
