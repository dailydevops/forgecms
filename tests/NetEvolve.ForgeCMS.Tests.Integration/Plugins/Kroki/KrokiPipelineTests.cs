namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins.Kroki;

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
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
}
