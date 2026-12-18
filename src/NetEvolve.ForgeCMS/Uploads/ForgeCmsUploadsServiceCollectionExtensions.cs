namespace NetEvolve.ForgeCMS.Uploads;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

internal static class ForgeCmsUploadsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeUploads(this IServiceCollection services)
    {
        _ = services.AddOptions<ForgeCmsOptions>().ValidateOnStart();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<ForgeCmsOptions>, UploadOptionsValidator>()
        );
        // Scoped: scanners of the host may be scoped.
        services.TryAddScoped<UploadValidator>();
        return services;
    }
}
