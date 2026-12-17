namespace NetEvolve.ForgeCMS.SecurityHeaders;

using Microsoft.Extensions.DependencyInjection;

internal static class ForgeCmsSecurityHeadersServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeSecurityHeaders(this IServiceCollection services)
    {
        _ = services.AddOptions<SecurityHeaderOptions>();
        return services;
    }
}
