namespace NetEvolve.ForgeCMS.Export;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

internal static class ForgeCmsExportServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeExport(this IServiceCollection services)
    {
        // Scoped: the exporter reads the stores and the renderer, which a host may register as scoped.
        services.TryAddScoped<StaticExporter>();
        return services;
    }
}
