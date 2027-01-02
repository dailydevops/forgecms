namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

public class PageOutputBoundTests
{
    private const int Limit = 16 * 1024 * 1024;

    [Test]
    [Arguments("/about")]
    [Arguments("/posts/")]
    public async Task OutputOverSixteenMiB_Answers500_IsNotCached_AndLogsAnError(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(Limit + 1, ct);

        var first = await host.GetAsync(path, cancellationToken: ct);
        var second = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(first.Status).IsEqualTo(500);
        _ = await Assert.That(first.Header("Cache-Control")).Contains("no-store");
        _ = await Assert.That(second.Status).IsEqualTo(500);
        // Logged by both renders: the failure is not cached.
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Count(e =>
                    e.Level == LogLevel.Error
                    && e.Message.Contains($"'{path}' is larger than", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(2);
    }

    [Test]
    public async Task OutputOfSixteenMiB_IsServed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(Limit, ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body.Length).IsEqualTo(Limit);
    }

    private static Task<RoutingHost> StartAsync(int length, CancellationToken ct) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(),
            StandardSite.Pages(),
            services: s =>
                s.AddSingleton(new OutputLength(length))
                    .Configure<ForgeTemplateOptions>(o =>
                        o.Registrations.Add(r => r.Use<SiteLayout, SizedSiteLayout>())
                    ),
            cancellationToken: ct
        );
}
