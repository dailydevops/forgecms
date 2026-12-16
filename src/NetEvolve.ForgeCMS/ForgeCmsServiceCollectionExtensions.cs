namespace NetEvolve.ForgeCMS;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.HotReload;
using NetEvolve.ForgeCMS.Markdown;
using NetEvolve.ForgeCMS.Messaging;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.SecurityHeaders;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Theming;

/// <summary>Composition root of the ForgeCMS core.</summary>
public static class ForgeCmsServiceCollectionExtensions
{
    /// <summary>Registers the ForgeCMS core services.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same <paramref name="services"/> instance.</returns>
    public static IServiceCollection AddForgeCms(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services
            .AddForgeMarkdown()
            .AddForgeTemplates()
            .AddForgeTheming()
            .AddForgeRouting()
            .AddForgeMessaging()
            .AddForgeHotReload()
            .AddForgeExport()
            .AddForgeSecurityHeaders();
    }
}
