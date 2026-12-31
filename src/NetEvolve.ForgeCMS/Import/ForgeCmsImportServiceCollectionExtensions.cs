namespace NetEvolve.ForgeCMS.Import;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Import;

internal static class ForgeCmsImportServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeImport(this IServiceCollection services)
    {
        // Always registered; without registered importers GetImporters() is empty. Scoped: the content store of a host may be.
        services.TryAddScoped<IImportService, ImportService>();
        return services;
    }
}
