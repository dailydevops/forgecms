namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins.Kroki;

using Markdig;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki;

/// <summary>
/// The Kroki plugin behind service discovery, the way the sample runs it (<c>AddServiceDefaults()</c>, default address
/// <c>http://kroki</c>). The Markdig pipeline is synchronous, so the plugin sends with <c>HttpClient.Send</c>, which skips the
/// discovery handler; this proves the address from <c>services:kroki:http:0</c> is used without a <c>BaseUrl</c>. No container runtime is needed: a local server stands in for Kroki.
/// </summary>
public class KrokiServiceDiscoveryTests
{
    private const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"></svg>";

    [Test]
    public async Task Render_TakesTheAspireConfigurationAddress_WithoutBaseUrl(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var builder = WebApplication.CreateSlimBuilder();
        _ = builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var kroki = builder.Build();
        _ = kroki.MapPost("/plantuml/svg", () => Results.Text(Svg, "image/svg+xml"));
        await kroki.StartAsync(cancellationToken);
        var address = kroki
            .Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.Single();

        var services = new ServiceCollection();
        _ = services.AddLogging();
        _ = services.AddSingleton<IConfiguration>(
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["services:kroki:http:0"] = address })
                .Build()
        );
        _ = services.AddServiceDiscovery();
        _ = services.ConfigureHttpClientDefaults(http => http.AddServiceDiscovery());
        _ = new ForgeCmsBuilder(services).AddKroki();
        await using var provider = services.BuildServiceProvider();
        var pipeline = new MarkdownPipelineBuilder();
        foreach (var configurator in provider.GetServices<IMarkdownPipelineConfigurator>())
        {
            configurator.Configure(pipeline);
        }

        var html = Markdown.ToHtml("```plantuml\nA -> B\n```", pipeline.Build());

        // HttpClient.Send skips the discovery handler, so the plugin reads the Aspire key itself (issue #575).
        _ = await Assert.That(html).Contains("<svg").And.DoesNotContain("language-plantuml");
        await kroki.StopAsync(cancellationToken);
    }
}
