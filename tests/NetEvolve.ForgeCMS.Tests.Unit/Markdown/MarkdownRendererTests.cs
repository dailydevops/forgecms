namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown;

using Markdig;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public class MarkdownRendererTests
{
    private sealed class CountingConfigurator : IMarkdownPipelineConfigurator
    {
        public int Parsed;

        public void Configure(MarkdownPipelineBuilder builder) => builder.DocumentProcessed += _ => Parsed++;
    }

    private sealed class StrikeConfigurator : IMarkdownPipelineConfigurator
    {
        public void Configure(MarkdownPipelineBuilder builder) => builder.UseSoftlineBreakAsHardlineBreak();
    }

    private static ServiceProvider Build(bool disableHtml, CountingConfigurator? configurator = null)
    {
        var services = new ServiceCollection();
        _ = services.AddForgeCms(o => o.DisableHtml = disableHtml).UseTempAuditDirectory();
        if (configurator is not null)
        {
            _ = services.AddSingleton<IMarkdownPipelineConfigurator>(configurator);
        }

        return services.BuildServiceProvider();
    }

    private static ContentItem Item(string body, string? version) =>
        new()
        {
            Id = ContentId.New(),
            Collection = "posts",
            Path = new ContentPath("posts/a.md"),
            Title = "A",
            Body = body,
            Version = version is null ? null : new ContentVersion(version),
        };

    [Test]
    public async Task Render_SameVersion_ParsesOnce(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var counter = new CountingConfigurator();
        using var provider = Build(false, counter);
        var renderer = provider.GetRequiredService<IMarkdownRenderer>();
        var item = Item("# Hi", "v1");

        var first = await renderer.RenderAsync(item, cancellationToken);
        var second = await renderer.RenderAsync(item, cancellationToken);

        _ = await Assert.That(second).IsEqualTo(first);
        _ = await Assert.That(counter.Parsed).IsEqualTo(1);
    }

    [Test]
    public async Task Render_NewVersion_ParsesAgain(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var counter = new CountingConfigurator();
        using var provider = Build(false, counter);
        var renderer = provider.GetRequiredService<IMarkdownRenderer>();
        var item = Item("# Hi", "v1");

        _ = await renderer.RenderAsync(item, cancellationToken);
        _ = await renderer.RenderAsync(
            item with
            {
                Version = new ContentVersion("v2"),
                Body = "# Ho",
            },
            cancellationToken
        );

        _ = await Assert.That(counter.Parsed).IsEqualTo(2);
    }

    [Test]
    public async Task Render_WithoutVersion_IsNotCached(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var counter = new CountingConfigurator();
        using var provider = Build(false, counter);
        var renderer = provider.GetRequiredService<IMarkdownRenderer>();
        var item = Item("x", null);

        _ = await renderer.RenderAsync(item, cancellationToken);
        _ = await renderer.RenderAsync(item, cancellationToken);

        _ = await Assert.That(counter.Parsed).IsEqualTo(2);
    }

    [Test]
    public async Task Render_String_IsNotCached(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var counter = new CountingConfigurator();
        using var provider = Build(false, counter);
        var renderer = provider.GetRequiredService<IMarkdownRenderer>();

        _ = await renderer.RenderAsync("x", cancellationToken);
        _ = await renderer.RenderAsync("x", cancellationToken);

        _ = await Assert.That(counter.Parsed).IsEqualTo(2);
    }

    [Test]
    public async Task Render_ConfiguratorsAreApplied(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var services = new ServiceCollection();
        _ = services.AddForgeCms().UseTempAuditDirectory();
        _ = services.AddSingleton<IMarkdownPipelineConfigurator>(new CountingConfigurator());
        _ = services.AddSingleton<IMarkdownPipelineConfigurator>(new StrikeConfigurator());
        using var provider = services.BuildServiceProvider();

        var html = await provider.GetRequiredService<IMarkdownRenderer>().RenderAsync("a\nb", cancellationToken);

        _ = await Assert.That(html).Contains("<br");
    }

    [Test]
    public async Task Render_DisableHtml_EscapesScript(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var provider = Build(true);

        var html = await provider
            .GetRequiredService<IMarkdownRenderer>()
            .RenderAsync("<script>alert(1)</script>", cancellationToken);

        _ = await Assert.That(html).DoesNotContain("<script>");
    }

    [Test]
    public async Task Render_HtmlEnabled_PassesRawHtmlThrough(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var provider = Build(false);

        var html = await provider.GetRequiredService<IMarkdownRenderer>().RenderAsync("<b>x</b>", cancellationToken);

        _ = await Assert.That(html).Contains("<b>x</b>");
    }

    [Test]
    [Arguments(true, "[x](javascript:alert(1))")]
    [Arguments(false, "[x](javascript:alert(1))")]
    [Arguments(true, "![x](javascript:alert(1))")]
    [Arguments(false, "![x](javascript:alert(1))")]
    [Arguments(false, "[x](JaVaScRiPt:alert(1))")]
    [Arguments(false, "[x](data:text/html;base64,AAAA)")]
    [Arguments(false, "<javascript:alert(1)>")]
    [Arguments(false, "[x](java&#9;script:alert(1))")]
    public async Task Render_DangerousScheme_IsNeutralized(
        bool disableHtml,
        string markdown,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var provider = Build(disableHtml);

        var html = await provider.GetRequiredService<IMarkdownRenderer>().RenderAsync(markdown, cancellationToken);

        _ = await Assert.That(html).DoesNotContain("href=\"javascript:", StringComparison.OrdinalIgnoreCase);
        _ = await Assert.That(html).DoesNotContain("src=\"javascript:", StringComparison.OrdinalIgnoreCase);
        _ = await Assert.That(html).DoesNotContain("data:");
    }

    [Test]
    [Arguments("[x](http://a.test/)", "http://a.test/")]
    [Arguments("[x](https://a.test/)", "https://a.test/")]
    [Arguments("[x](mailto:a@a.test)", "mailto:a@a.test")]
    [Arguments("[x](/rel/page?q=a:b)", "/rel/page?q=a:b")]
    [Arguments("[x](page.html#a:b)", "page.html#a:b")]
    [Arguments("[x]()", "href=\"\"")]
    [Arguments("<https://a.test/>", "href=\"https://a.test/\"")]
    public async Task Render_AllowedTarget_IsKept(string markdown, string expected, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var provider = Build(false);

        var html = await provider.GetRequiredService<IMarkdownRenderer>().RenderAsync(markdown, cancellationToken);

        _ = await Assert.That(html).Contains(expected);
    }

    [Test]
    public async Task Render_FencedCode_EmitsLanguageClassOnly(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var provider = Build(false);

        var html = await provider
            .GetRequiredService<IMarkdownRenderer>()
            .RenderAsync("```csharp\nvar a = 1;\n```", cancellationToken);

        _ = await Assert.That(html).Contains("<code class=\"language-csharp\">");
    }

    [Test]
    public async Task Render_RepresentativeDocument_MatchesSnapshot(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var provider = Build(false);
        const string markdown = """
            # Title

            ## Sub

            | A | B |
            |---|---|
            | 1 | 2 |

            ```csharp
            var a = 1;
            ```

            [link](https://a.test/) and ![img](/img/a.png "t") and [bad](javascript:x)
            """;

        var html = await provider.GetRequiredService<IMarkdownRenderer>().RenderAsync(markdown, cancellationToken);

        _ = await Verify(html, "html");
    }

    [Test]
    public async Task Constructor_NullArguments_Throw(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var provider = Build(false);
        var cache = provider.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>();
        var options = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ForgeCmsOptions>>();
        var renderer = provider.GetRequiredService<IMarkdownRenderer>();

        _ = await Assert.That(() => renderer.RenderAsync((string)null!).AsTask()).Throws<ArgumentNullException>();
        _ = await Assert.That(() => renderer.RenderAsync((ContentItem)null!).AsTask()).Throws<ArgumentNullException>();
        _ = await Assert.That(() => Create(null!, options, [])).Throws<ArgumentNullException>();
        _ = await Assert.That(() => Create(cache, null!, [])).Throws<ArgumentNullException>();
        _ = await Assert.That(() => Create(cache, options, null!)).Throws<ArgumentNullException>();
    }

    private static IMarkdownRenderer Create(
        Microsoft.Extensions.Caching.Hybrid.HybridCache cache,
        Microsoft.Extensions.Options.IOptions<ForgeCmsOptions> options,
        IEnumerable<IMarkdownPipelineConfigurator> configurators
    ) => Construct(cache, options, configurators);

    private static IMarkdownRenderer Construct(object cache, object options, object configurators)
    {
        try
        {
            return (IMarkdownRenderer)
                Activator.CreateInstance(
                    typeof(ForgeCmsOptions).Assembly.GetType("NetEvolve.ForgeCMS.Markdown.MarkdownRenderer")!,
                    cache,
                    options,
                    configurators
                )!;
        }
        catch (System.Reflection.TargetInvocationException ex)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
            throw;
        }
    }
}
