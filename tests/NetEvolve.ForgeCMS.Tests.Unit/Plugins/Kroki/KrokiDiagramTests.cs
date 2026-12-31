namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Kroki;

using System.Net;
using Markdig;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki;

public class KrokiDiagramTests
{
    private const string Plantuml = "```plantuml\nAlice -> Bob: Hi\n```";

    private sealed class ListLogger : ILoggerProvider, ILogger
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public void Dispose() { }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Entries.Add((logLevel, formatter(state, exception)));
    }

    private static (MarkdownPipeline Pipeline, FakeKroki Kroki, ListLogger Log, ServiceProvider Provider) Build(
        Action<KrokiOptions>? configure = null,
        bool disableHtml = false,
        TimeProvider? time = null
    )
    {
        var kroki = new FakeKroki();
        var log = new ListLogger();
        var services = new ServiceCollection();
        _ = services.AddLogging(l => l.AddProvider(log));
        kroki.Register(services);
        if (time is not null)
        {
            _ = services.AddSingleton(time);
        }

        _ = new ForgeCmsBuilder(services).AddKroki(o =>
        {
            o.BaseUrl = new Uri("http://kroki"); // explicit, so the startup warning of the default does not count here
            configure?.Invoke(o);
        });
        var provider = services.BuildServiceProvider();
        var builder = new MarkdownPipelineBuilder().UseAdvancedExtensions();
        if (disableHtml)
        {
            _ = builder.DisableHtml();
        }

        foreach (var configurator in provider.GetServices<IMarkdownPipelineConfigurator>())
        {
            configurator.Configure(builder);
        }

        return (builder.Build(), kroki, log, provider);
    }

    [Test]
    public async Task DiagramBlock_IsReplacedByInlineSvg_FromTheConfiguredBaseUrl(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (pipeline, kroki, _, provider) = Build(o => o.BaseUrl = new Uri("http://kroki.test:8000/"));
        using var owned = provider;

        var html = Markdown.ToHtml(Plantuml, pipeline);

        _ = await Assert.That(html).Contains("<svg").And.DoesNotContain("<pre>").And.DoesNotContain("<script");
        _ = await Assert.That(kroki.Requests.Count).IsEqualTo(1);
        _ = await Assert.That(kroki.Requests[0].Method).IsEqualTo(HttpMethod.Post);
        _ = await Assert.That(kroki.Requests[0].Uri!.ToString()).IsEqualTo("http://kroki.test:8000/plantuml/svg");
        _ = await Assert.That(kroki.Requests[0].Body).IsEqualTo("Alice -> Bob: Hi\n");
        _ = await Verify(html, "html");
    }

    [Test]
    public async Task DiagramBlock_WithRawHtmlDisabled_IsStillRendered(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (pipeline, _, _, provider) = Build(disableHtml: true);
        using var owned = provider;

        _ = await Assert.That(Markdown.ToHtml(Plantuml, pipeline)).Contains("<svg");
    }

    [Test]
    public async Task OtherLanguage_IsLeftAloneAndNeverRequested(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (pipeline, kroki, _, provider) = Build();
        using var owned = provider;

        var html = Markdown.ToHtml("```csharp\nvar a = 1;\n```\n\n```\nplain\n```", pipeline);

        _ = await Assert.That(html).Contains("language-csharp").And.DoesNotContain("<svg");
        _ = await Assert.That(kroki.Requests).IsEmpty();
    }

    [Test]
    public async Task ConfiguredLanguage_IsMatchedIgnoringCase(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (pipeline, kroki, _, provider) = Build(o =>
        {
            o.Languages.Clear();
            _ = o.Languages.Add("mermaid");
        });

        _ = await Assert.That(Markdown.ToHtml("```MERMAID\ngraph TD\n```", pipeline)).Contains("<svg");
        _ = await Assert.That(kroki.Requests[0].Uri!.AbsolutePath).IsEqualTo("/mermaid/svg");
    }

    [Test]
    [Arguments(HttpStatusCode.InternalServerError)]
    [Arguments(HttpStatusCode.BadRequest)]
    public async Task ServiceError_ShowsTheSource_AndLogsOneWarning(HttpStatusCode status, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (pipeline, kroki, log, provider) = Build();
        using var owned = provider;
        kroki.Respond = () => new HttpResponseMessage(status);

        var html = Markdown.ToHtml(Plantuml, pipeline);

        _ = await Assert
            .That(html)
            .Contains("language-plantuml")
            .And.Contains("Alice -&gt; Bob: Hi")
            .And.DoesNotContain("<svg");
        _ = await Assert.That(log.Entries.Count(e => e.Level == LogLevel.Warning)).IsEqualTo(1);
    }

    [Test]
    public async Task UnreachableService_ShowsTheSource_AndLogsOneWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (pipeline, kroki, log, provider) = Build();
        using var owned = provider;
        kroki.Respond = () => throw new HttpRequestException("down");

        var html = Markdown.ToHtml(Plantuml, pipeline);

        _ = await Assert.That(html).Contains("language-plantuml").And.DoesNotContain("<svg");
        _ = await Assert.That(log.Entries.Count(e => e.Level == LogLevel.Warning)).IsEqualTo(1);
    }

    [Test]
    [Arguments("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>")]
    [Arguments("<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"></svg>")]
    [Arguments("<svg xmlns=\"http://www.w3.org/2000/svg\"><foreignObject><div/></foreignObject></svg>")]
    [Arguments("<svg xmlns=\"http://www.w3.org/2000/svg\"><a href=\"javascript:alert(1)\"/></svg>")]
    [Arguments("<html>not an svg</html>")]
    [Arguments("")]
    public async Task UnsafeOrNoSvg_IsRefused_AndTheSourceIsShown(string body, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (pipeline, kroki, log, provider) = Build();
        using var owned = provider;
        kroki.Respond = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };

        var html = Markdown.ToHtml(Plantuml, pipeline);

        _ = await Assert
            .That(html)
            .Contains("language-plantuml")
            .And.DoesNotContain("<svg")
            .And.DoesNotContain("alert(1)\"");
        _ = await Assert.That(log.Entries.Count(e => e.Level == LogLevel.Warning)).IsEqualTo(1);
    }

    [Test]
    public async Task OversizedSvg_IsRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (pipeline, _, log, provider) = Build(o => o.MaxSvgBytes = 20);
        using var owned = provider;

        _ = await Assert.That(Markdown.ToHtml(Plantuml, pipeline)).Contains("language-plantuml");
        _ = await Assert.That(log.Entries.Count(e => e.Level == LogLevel.Warning)).IsEqualTo(1);
    }

    [Test]
    public async Task SourceOfAFailedDiagram_IsNotLoggedBecauseItIsAuthorContent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (pipeline, kroki, log, provider) = Build();
        using var owned = provider;
        kroki.Respond = () => new HttpResponseMessage(HttpStatusCode.BadRequest);

        _ = Markdown.ToHtml(Plantuml, pipeline);

        _ = await Assert.That(log.Entries.Any(e => e.Message.Contains("Alice", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    [Arguments("relative")]
    [Arguments("ftp://kroki.test")]
    [Arguments("http://user:pw@kroki.test")]
    [Arguments("http://kroki.test/?a=b")]
    public async Task InvalidBaseUrl_Throws(string value, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert
            .That(() =>
                new ForgeCmsBuilder(new ServiceCollection()).AddKroki(o =>
                    o.BaseUrl = new Uri(value, UriKind.RelativeOrAbsolute)
                )
            )
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task InvalidOtherOptions_Throw(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert
            .That(() => new ForgeCmsBuilder(new ServiceCollection()).AddKroki(o => o.Languages.Add("a/b")))
            .Throws<ArgumentException>();
        _ = await Assert
            .That(() => new ForgeCmsBuilder(new ServiceCollection()).AddKroki(o => o.Timeout = TimeSpan.Zero))
            .Throws<ArgumentException>();
        _ = await Assert
            .That(() => new ForgeCmsBuilder(new ServiceCollection()).AddKroki(o => o.MaxSvgBytes = 0))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Svg_IdsAreNamespacedPerDiagram_SoSeveralDiagramsOnOnePageDoNotClash(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (pipeline, kroki, _, provider) = Build();
        using var owned = provider;
        kroki.Respond = () =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\"><defs><linearGradient id=\"g\"/><path id=\"p\"/></defs>"
                        + "<rect fill=\"url(#g)\"/><use xlink:href=\"#p\"/><use href=\"#other\"/></svg>"
                ),
            };
        const string Markdown2 = Plantuml + "\n\n```plantuml\nBob -> Alice: Hi\n```";

        var html = Markdown.ToHtml(Markdown2, pipeline);
        var again = Markdown.ToHtml(Markdown2, pipeline);

        var ids = System
            .Text.RegularExpressions.Regex.Matches(html, "\\sid=\"([^\"]+)\"")
            .Select(m => m.Groups[1].Value)
            .ToList();
        _ = await Assert.That(ids).Count().IsEqualTo(4);
        _ = await Assert.That(ids.Distinct().Count()).IsEqualTo(4);
        _ = await Assert
            .That(html)
            .DoesNotContain("id=\"g\"")
            .And.DoesNotContain("url(#g)")
            .And.DoesNotContain("\"#p\"");
        // every reference points at an id of the same document; a reference to an id the SVG never defined is left alone.
        _ = await Assert.That(html).Contains("href=\"#other\"");
        foreach (var id in ids.Where(i => i[^1] == 'g'))
        {
            _ = await Assert.That(html).Contains($"url(#{id})");
        }

        foreach (var id in ids.Where(i => i[^1] == 'p'))
        {
            _ = await Assert.That(html).Contains($"href=\"#{id}\"");
        }

        // deterministic: the same content renders the same ids
        _ = await Assert.That(again).IsEqualTo(html);
    }

    [Test]
    public async Task SameDiagram_IsRequestedOnlyOnce_WhereverItIsRendered(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (pipeline, kroki, _, provider) = Build();
        using var owned = provider;

        var first = Markdown.ToHtml(Plantuml, pipeline);
        var second = Markdown.ToHtml(Plantuml, pipeline);
        _ = Markdown.ToHtml("```graphviz\nAlice -> Bob: Hi\n```", pipeline);

        _ = await Assert.That(second).IsEqualTo(first);
        // same source in another language is another diagram
        _ = await Assert.That(kroki.Requests.Count).IsEqualTo(2);
    }

    [Test]
    public async Task TransientFailure_IsRetriedAfterAShortWhile_AndLoggedOncePerAttempt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var time = new FakeTimeProvider();
        var (pipeline, kroki, log, provider) = Build(time: time);
        using var owned = provider;
        kroki.Respond = () => throw new HttpRequestException("down");

        _ = Markdown.ToHtml(Plantuml, pipeline);
        _ = Markdown.ToHtml(Plantuml, pipeline);
        var callsBefore = kroki.Requests.Count;
        var warningsBefore = log.Entries.Count(e => e.Level == LogLevel.Warning);
        time.Advance(TimeSpan.FromSeconds(31));
        kroki.Respond = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(FakeKroki.Svg) };
        var html = Markdown.ToHtml(Plantuml, pipeline);

        _ = await Assert.That(callsBefore).IsEqualTo(1);
        _ = await Assert.That(warningsBefore).IsEqualTo(1);
        _ = await Assert.That(html).Contains("<svg");
        _ = await Assert.That(kroki.Requests.Count).IsEqualTo(2);
    }

    // The default Content-Security-Policy (style-src 'self') drops inline style attributes: PlantUML draws its lines only there.
    [Test]
    public async Task InlineStyles_BecomePresentationAttributes_SoTheDefaultPolicyKeepsThem(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (pipeline, kroki, _, provider) = Build();
        using var owned = provider;
        kroki.Respond = () =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "<svg xmlns=\"http://www.w3.org/2000/svg\" style=\"width:10px;background:#FFFFFF;\">"
                        + "<line stroke=\"red\" style=\"stroke:#181818;stroke-width:0.5;stroke-dasharray:5.0,5.0;\"/>"
                        + "<rect style=\"fill: url(http://evil.test/x.svg#a) !important; opacity: 0.5 !important\"/>"
                        + "<path style=\"fill:url(#g);behavior:x\"/><linearGradient id=\"g\"/></svg>"
                ),
            };

        var html = Markdown.ToHtml(Plantuml, pipeline);

        _ = await Assert
            .That(html)
            .DoesNotContain("style=")
            .And.Contains("<line stroke=\"#181818\" stroke-width=\"0.5\" stroke-dasharray=\"5.0,5.0\"")
            .And.Contains("<rect opacity=\"0.5\"")
            .And.DoesNotContain("evil.test")
            .And.DoesNotContain("behavior")
            .And.Contains("fill=\"url(#kroki-")
            // the background of the diagram stays, so dark lines are readable on a dark page
            .And.Contains("<rect width=\"100%\" height=\"100%\" fill=\"#FFFFFF\" />");
    }
}
