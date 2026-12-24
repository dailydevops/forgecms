namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Plugins.NuGet;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The NuGet plugin end to end: a page with the directive, a fake service and a fake clock.</summary>
public class NuGetPluginTests
{
    private sealed class FakeService : HttpMessageHandler
    {
        internal string Version { get; } = "2.1.0";

        internal int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            var json =
                $$"""{"totalHits":1,"data":[{"id":"Synthetic.Package","version":"{{Version}}","totalDownloads":4711,"versions":[]}]}""";
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json"),
                }
            );
        }
    }

    [Test]
    public async Task Directive_ShowsTheNameFirst_ThenTheFiguresAfterTheBackgroundFetch_AndNothingIsFetchedInTheRequest(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var clock = new FakeTimeProvider(new DateTimeOffset(2027, 5, 1, 8, 0, 0, TimeSpan.Zero));
        using var service = new FakeService();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [
                .. StandardSite.Pages(),
                new SeedPage(
                    "pages/pkg.md",
                    "Package",
                    "::nuget{id=\"Synthetic.Package\"}\n\n::nuget{id=\"Unlisted.Package\"}\n"
                ),
            ],
            services: s =>
            {
                _ = s.AddSingleton<TimeProvider>(clock);
                _ = new PluginTestBuilder(s).AddNuGet(["Synthetic.Package"], service);
            },
            cancellationToken: ct
        );

        var before = await host.GetAsync("/pkg", cancellationToken: ct);
        var again = await host.GetAsync("/pkg", cancellationToken: ct);
        _ = await Assert.That(again.Body).IsEqualTo(before.Body);
        _ = await Assert.That(before.Body).Contains("href=\"https://www.nuget.org/packages/Synthetic.Package\"");
        _ = await Assert.That(before.Body).DoesNotContain("total downloads");
        _ = await Assert.That(service.Calls).IsEqualTo(0);

        clock.Advance(NuGetFetcher.InitialDelay);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        string body;
        do
        {
            await Task.Delay(25, ct);
            body = (await host.GetAsync("/pkg", cancellationToken: ct)).Body;
        } while (!body.Contains("total downloads", StringComparison.Ordinal) && DateTime.UtcNow < deadline);

        _ = await Assert.That(body).Contains("4711 total downloads, latest version 2.1.0");
        _ = await Assert.That(body).Contains("Unlisted.Package</a></p>");
    }
}
