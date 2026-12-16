namespace NetEvolve.ForgeCMS;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.Hosting;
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
    /// <returns>A builder whose <see cref="IForgeCmsBuilder.Services"/> is the same <paramref name="services"/> instance.</returns>
    public static IForgeCmsBuilder AddForgeCms(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _ = services
            .AddForgeMarkdown()
            .AddForgeTemplates()
            .AddForgeTheming()
            .AddForgeRouting()
            .AddForgeMessaging()
            .AddForgeHotReload()
            .AddForgeExport()
            .AddForgeSecurityHeaders();

        return new ForgeCmsBuilder(services);
    }
}
