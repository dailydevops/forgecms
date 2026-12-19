namespace NetEvolve.ForgeCMS.Tests.Integration.Caching;

using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Caching;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Plugins;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>A plugin-style service asks the core through dependency injection to drop the cached pages.</summary>
public class SiteCacheInvalidatorTests
{
    private sealed class CountingAuditStore : IAuditStore
    {
        internal int Appended { get; private set; }

        public ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Appended++;
            return ValueTask.CompletedTask;
        }

        public ValueTask<AuditPage> ReadAsync(AuditQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    [Test]
    public async Task Refresh_ThroughDependencyInjection_ShowsTheNewDataOnTheNextRequest(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var handler = new SampleContentHandler();
        var audit = new CountingAuditStore();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [.. StandardSite.Pages(), new SeedPage("pages/live.md", "Live page", "::live-data\n")],
            services: s =>
            {
                _ = new PluginTestBuilder(s)
                    .ConfigureServices(x =>
                    {
                        _ = x.AddSingleton<LiveData>().AddSingleton<LiveRefresher>();
                        _ =
                            x.AddSingleton<NetEvolve.Pulse.Extensibility.IEventHandler<Abstractions.Messaging.ContentChanged>>(
                                handler
                            );
                    })
                    .AddForgeCmsPlugin<LivePlugin>();
                _ = s.AddSingleton<IAuditStore>(audit);
            },
            cancellationToken: ct
        );

        var first = await host.GetAsync("/live", cancellationToken: ct);
        _ = await Assert.That(first.Body).Contains("live:old");

        await host.Services.GetRequiredService<LiveRefresher>().RefreshAsync("new", ct);
        var second = await host.GetAsync("/live", cancellationToken: ct);

        _ = await Assert.That(second.Body).Contains("live:new");
        _ = await Assert.That(handler.Handled).IsEqualTo(0);
        _ = await Assert.That(audit.Appended).IsEqualTo(0);
    }
}
