namespace NetEvolve.ForgeCMS.ExternalLinks;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

internal static class ForgeCmsExternalLinksServiceCollectionExtensions
{
    // Always registered as a hosted service, inert unless ExternalLinkCheck.Enabled is set.
    internal static IServiceCollection AddForgeExternalLinks(this IServiceCollection services)
    {
        if (services.Any(d => d.ServiceType == typeof(ExternalLinkCheckService)))
        {
            return services;
        }

        _ = services.AddSingleton(sp => new ExternalLinkCheckService(
            sp.GetRequiredService<IContentDiagnosticsSink>(),
            sp.GetRequiredService<IOptions<ForgeCmsOptions>>().Value.ExternalLinkCheck,
            sp.GetService<TimeProvider>() ?? TimeProvider.System,
            sp.GetRequiredService<ILogger<ExternalLinkCheckService>>()
        ));
        _ = services.AddSingleton<IExternalLinkSink>(sp => sp.GetRequiredService<ExternalLinkCheckService>());
        _ = services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<ExternalLinkCheckService>());
        return services;
    }
}
