namespace NetEvolve.ForgeCMS.Plugins.NuGet;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>The <c>AddNuGet</c> call of the plugin package.</summary>
public static class NuGetPluginExtensions
{
    /// <summary>
    /// Adds the NuGet plugin: the <c>::nuget{id="Package.Id"}</c> directive and a background service that fetches the
    /// figures of the listed packages from the public NuGet search service.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="packageIds">
    /// The package ids the plugin may fetch, at most 20, each 1 to 100 ASCII letters, digits, <c>-</c>, <c>_</c> and
    /// <c>.</c>. A directive naming another package shows the name only.
    /// </param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    /// <exception cref="ArgumentException">The list has more than 20 entries or an invalid entry; the host does not start.</exception>
    public static IForgeCmsBuilder AddNuGet(this IForgeCmsBuilder builder, IEnumerable<string> packageIds) =>
        builder.AddNuGet(packageIds, null);

    internal static IForgeCmsBuilder AddNuGet(
        this IForgeCmsBuilder builder,
        IEnumerable<string> packageIds,
        HttpMessageHandler? handler
    )
    {
        ArgumentNullException.ThrowIfNull(builder);
        var ids = NuGetPackageIds.Create(packageIds);
        return builder
            .ConfigureServices(services =>
            {
                _ = services.AddSingleton(ids).AddSingleton<NuGetSnapshot>().AddSingleton<NuGetDiagnostics>();
                _ = services.AddSingleton(sp => new NuGetClient(
                    new HttpClient(handler ?? NuGetClient.CreateHandler(), handler is null)
                    {
                        Timeout = System.Threading.Timeout.InfiniteTimeSpan,
                    },
                    sp.GetRequiredService<TimeProvider>()
                ));
                services.TryAddSingleton(TimeProvider.System);
                _ = services.AddHostedService<NuGetFetcher>();
            })
            .AddForgeCmsPlugin<NuGetPlugin>();
    }
}
