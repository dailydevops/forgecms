namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins.Kroki;

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.StaticOnDemand;
using NetEvolve.ForgeCMS.Tests.Integration.Taxonomy;

/// <summary>
/// The Kroki plugin through the real pipeline with a fake Kroki handler. No container runtime is needed: the AppHost resource
/// is not used here.
/// </summary>
public class KrokiPipelineTests
{
    private const string Svg =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><rect width=\"10\" height=\"10\"/></svg>";

    private sealed class CountingHandler(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls;

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _ = Interlocked.Increment(ref Calls);
            return respond();
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(Send(request, cancellationToken));
    }

    private static Task<RoutingHost> StartAsync(CountingHandler handler, CancellationToken ct) =>
        LocalizedSite.StartAsync(
            ct,
            pages: [new SeedPage("posts/diagram.md", "Diagram", "Before\n\n```plantuml\nA -> B\n```\n\nAfter")],
            services: s =>
            {
                _ = s.AddHttpClient(KrokiOptions.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
                _ = new ForgeCmsBuilder(s).AddKroki();
            }
        );

    [Test]
    public async Task Page_ContainsTheSvg_AndNoScript_AndKrokiIsAskedOncePerContentVersion(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var handler = new CountingHandler(() =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Svg) }
        );
        await using var host = await StartAsync(handler, ct);

        var first = await host.GetAsync("/posts/diagram", cancellationToken: ct);
        var second = await host.GetAsync("/posts/diagram", cancellationToken: ct);

        _ = await Assert.That(first.Status).IsEqualTo(200);
        _ = await Assert.That(first.Body).Contains(Svg);
        _ = await Assert.That(first.Body).DoesNotContain("language-plantuml");
        _ = await Assert.That(second.Body).Contains(Svg);
        _ = await Assert.That(handler.Calls).IsEqualTo(1);
    }

    [Test]
    public async Task Page_WhenKrokiFails_StillRendersWithTheSource(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var handler = new CountingHandler(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        await using var host = await StartAsync(handler, ct);

        var response = await host.GetAsync("/posts/diagram", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert
            .That(response.Body)
            .Contains("language-plantuml")
            .And.Contains("A -&gt; B")
            .And.DoesNotContain("<svg");
    }

    private const string DiagramPage = "Before\n\n```plantuml\nA -> B\n```\n\nAfter";

    private static Action<IServiceCollection> Kroki(HttpMessageHandler handler, TimeProvider time) =>
        s =>
        {
            _ = s.AddSingleton(time);
            _ = s.AddHttpClient(KrokiOptions.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
            _ = new ForgeCmsBuilder(s).AddKroki();
        };

    // Answers with the status on the first request, with the SVG afterwards: a Kroki service that comes back.
    private static CountingHandler FailingOnce(HttpStatusCode status)
    {
        var answers = 0;
        return new CountingHandler(() =>
            Interlocked.Increment(ref answers) == 1
                ? new HttpResponseMessage(status)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Svg) }
        );
    }

    [Test]
    public async Task TransientFailure_IsNotCached_SoThePageRecovers(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var handler = FailingOnce(HttpStatusCode.ServiceUnavailable);
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var host = await LocalizedSite.StartAsync(
            ct,
            pages: [new SeedPage("posts/diagram.md", "Diagram", DiagramPage)],
            services: Kroki(handler, time)
        );

        var down = await host.GetAsync("/posts/diagram", cancellationToken: ct);
        var withinMemo = await host.GetAsync("/posts/diagram", cancellationToken: ct);
        var callsWhileDown = handler.Calls;
        time.Advance(TimeSpan.FromSeconds(31));
        var up = await host.GetAsync("/posts/diagram", cancellationToken: ct);
        var cached = await host.GetAsync("/posts/diagram", cancellationToken: ct);

        _ = await Assert.That(down.Body).Contains("language-plantuml");
        _ = await Assert.That(down.Header("Cache-Control")).IsEqualTo("private, no-cache");
        _ = await Assert.That(withinMemo.Body).Contains("language-plantuml");
        _ = await Assert.That(callsWhileDown).IsEqualTo(1);
        _ = await Assert.That(up.Body).Contains(Svg);
        _ = await Assert.That(up.Header("Cache-Control")).StartsWith("public");
        _ = await Assert.That(cached.Body).Contains(Svg);
        _ = await Assert.That(handler.Calls).IsEqualTo(2);
    }

    [Test]
    public async Task RejectedDiagram_StaysCachedWithTheSource(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var handler = FailingOnce(HttpStatusCode.BadRequest);
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var host = await LocalizedSite.StartAsync(
            ct,
            pages: [new SeedPage("posts/diagram.md", "Diagram", DiagramPage)],
            services: Kroki(handler, time)
        );

        _ = await host.GetAsync("/posts/diagram", cancellationToken: ct);
        time.Advance(TimeSpan.FromSeconds(31));
        var second = await host.GetAsync("/posts/diagram", cancellationToken: ct);

        _ = await Assert.That(second.Body).Contains("language-plantuml");
        _ = await Assert.That(handler.Calls).IsEqualTo(1);
    }

    [Test]
    public async Task TransientFailure_IsNotStoredAsOnDemandPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var handler = FailingOnce(HttpStatusCode.ServiceUnavailable);
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var host = await StaticHost.StartAsync(
            pages: [new SeedPage("pages/diagram.md", "Diagram", DiagramPage)],
            services: Kroki(handler, time),
            cancellationToken: ct
        );

        var down = await host.GetAsync("/diagram", cancellationToken: ct);
        var storedWhileDown = host.StoredFiles;
        time.Advance(TimeSpan.FromSeconds(31));
        var up = await host.GetAsync("/diagram", cancellationToken: ct);

        _ = await Assert.That(down.Body).Contains("language-plantuml");
        _ = await Assert.That(storedWhileDown).IsEmpty();
        _ = await Assert.That(up.Body).Contains(Svg);
        _ = await Assert.That(host.StoredFiles).Count().IsEqualTo(1);
    }
}
