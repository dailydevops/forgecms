namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

public class DirectiveParsingTests
{
    [Test]
    public async Task Render_BlockDirective_EmitsPlaceholderWithInnerHtml(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync(":::note{kind=\"warning\"}\nHello *you*\n:::", cancellationToken);

        _ = await Assert
            .That(html)
            .IsEqualTo(
                "<forge-directive name=\"note\" attr-kind=\"warning\"><p>Hello <em>you</em></p>\n</forge-directive>\n"
            );
    }

    [Test]
    public async Task Render_LeafDirective_EmitsEmptyPlaceholder(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync("before\n\n::note{kind=\"info\"}\n\nafter", cancellationToken);

        _ = await Assert
            .That(html)
            .IsEqualTo(
                "<p>before</p>\n<forge-directive name=\"note\" attr-kind=\"info\"></forge-directive>\n<p>after</p>\n"
            );
    }

    [Test]
    public async Task Render_LeafWithoutAttributes_EmitsPlaceholder(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync("::note", cancellationToken);

        _ = await Assert.That(html).IsEqualTo("<forge-directive name=\"note\"></forge-directive>\n");
    }

    [Test]
    public async Task Render_NestedDirectives_NestPlaceholders(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync("::::note{kind=\"a\"}\n:::note{kind=\"b\"}\nx\n:::\n::::", cancellationToken);

        _ = await Assert
            .That(html)
            .IsEqualTo(
                "<forge-directive name=\"note\" attr-kind=\"a\">\n<forge-directive name=\"note\" attr-kind=\"b\"><p>x</p>\n</forge-directive>\n</forge-directive>\n"
            );
    }

    [Test]
    public async Task Render_UnknownBlockDirective_RendersSourceAndWarnsOncePerName(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync(
            ":::box{a=\"<b>\"}\ninner\n:::\n\n:::box\nagain\n:::\n\n::other{x=\"1\"}\n\n::other",
            cancellationToken
        );

        _ = await Assert
            .That(html)
            .IsEqualTo(
                "<p>:::box{a=&quot;&lt;b&gt;&quot;}</p>\n<p>inner</p>\n<p>:::</p>\n<p>:::box</p>\n<p>again</p>\n<p>:::</p>\n<p>::other{x=&quot;1&quot;}</p>\n<p>::other</p>\n"
            );
        _ = await Assert.That(host.Logs.Warnings.Count).IsEqualTo(2);
        _ = await Assert.That(host.Logs.Warnings[0]).Contains("box");
        _ = await Assert.That(host.Logs.Warnings[1]).Contains("other");
    }

    [Test]
    public async Task Render_UnknownDirectiveInSecondDocument_WarnsAgain(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        _ = await host.RenderAsync("::box", cancellationToken);
        _ = await host.RenderAsync("::box", cancellationToken);

        _ = await Assert.That(host.Logs.Warnings.Count).IsEqualTo(2);
    }

    [Test]
    [Arguments(":::no_te\nx\n:::", "<p>:::no_te</p>\n<p>x</p>\n<p>:::</p>\n")]
    [Arguments("::no_te", "<p>::no_te</p>\n")]
    [Arguments(":::a<b>c\nx\n:::", "<p>:::a&lt;b&gt;c</p>\n<p>x</p>\n<p>:::</p>\n")]
    public async Task Render_InvalidName_IsNotADirective(
        string markdown,
        string expected,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync(markdown, cancellationToken);

        _ = await Assert.That(html).IsEqualTo(expected);
        _ = await Assert.That(host.Logs.Warnings).IsEmpty();
    }

    [Test]
    public async Task Render_LeafWithTrailingText_IsNotADirective(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync("::note{kind=\"a\"} trailing", cancellationToken);

        _ = await Assert.That(html).DoesNotContain("forge-directive");
    }

    [Test]
    public async Task Render_InvalidAttributeNameAndDuplicate_AreDropped(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync("::note{kind=\"a\" KIND=\"b\" x_y=\"c\" y=\"d\"}", cancellationToken);

        _ = await Assert
            .That(html)
            .IsEqualTo("<forge-directive name=\"note\" attr-kind=\"a\" attr-y=\"d\"></forge-directive>\n");
    }

    [Test]
    [Arguments("    ::note")]
    [Arguments("::")]
    [Arguments("::note{")]
    [Arguments("::note{kind=\"a\"")]
    [Arguments("::: ")]
    public async Task Render_MalformedLeaf_IsNotADirective(string markdown, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync(markdown, cancellationToken);

        _ = await Assert.That(html).DoesNotContain("forge-directive");
        _ = await Assert.That(host.Logs.Warnings).IsEmpty();
    }

    [Test]
    public async Task Render_UnclosedBlockDirective_ClosesAtEndOfDocument(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var known = await host.RenderAsync(":::note\nopen", cancellationToken);
        var unknown = await host.RenderAsync(":::box\nopen", cancellationToken);

        _ = await Assert.That(known).IsEqualTo("<forge-directive name=\"note\"><p>open</p>\n</forge-directive>\n");
        _ = await Assert.That(unknown).IsEqualTo("<p>:::box</p>\n<p>open</p>\n");
    }

    [Test]
    public async Task Render_AttributeWithoutValue_IsEmpty(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new DirectiveTestHost();

        var html = await host.RenderAsync("::note{flag}", cancellationToken);

        _ = await Assert.That(html).IsEqualTo("<forge-directive name=\"note\" attr-flag=\"\"></forge-directive>\n");
    }
}
