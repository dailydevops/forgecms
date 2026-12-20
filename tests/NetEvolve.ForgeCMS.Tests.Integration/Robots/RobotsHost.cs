namespace NetEvolve.ForgeCMS.Tests.Integration.Robots;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

internal static class RobotsHost
{
    internal const string Base = "https://example.test";

    internal static Task<RoutingHost> StartAsync(
        IReadOnlyList<SeedPage>? pages = null,
        Action<ForgeCmsOptions>? options = null,
        Action<IForgeCmsBuilder>? plugins = null,
        CancellationToken ct = default
    ) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(),
            pages ?? StandardSite.Pages(),
            options,
            s => plugins?.Invoke(new ForgeCmsBuilder(s)),
            cancellationToken: ct
        );

    internal static IReadOnlyList<ContentDiagnosticEntry> Entries(RoutingHost host, string code) =>
        [.. host.Services.GetRequiredService<IContentDiagnostics>().GetEntries().Where(e => e.Code == code)];
}
