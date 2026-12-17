namespace NetEvolve.ForgeCMS;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Assets;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.HotReload;
using NetEvolve.ForgeCMS.Http;
using NetEvolve.ForgeCMS.Markdown;
using NetEvolve.ForgeCMS.Messaging;
using NetEvolve.ForgeCMS.Preview;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.SecurityHeaders;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Theming;

/// <summary>Composition root of the ForgeCMS core.</summary>
public static class ForgeCmsServiceCollectionExtensions
{
    /// <summary>Registers the ForgeCMS core services.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">An optional delegate that configures <see cref="ForgeCmsOptions"/>.</param>
    /// <returns>A builder whose <see cref="IForgeCmsBuilder.Services"/> is the same <paramref name="services"/> instance.</returns>
    public static IForgeCmsBuilder AddForgeCms(
        this IServiceCollection services,
        Action<ForgeCmsOptions>? configure = null
    )
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = services.AddOptions<ForgeCmsOptions>();
        if (configure is not null)
        {
            _ = options.Configure(configure);
        }

        _ = services
            .AddForgeMarkdown()
            .AddForgeTemplates()
            .AddForgeTheming()
            .AddForgeRouting()
            .AddForgeAssets()
            .AddForgeHttp()
            .AddForgePreview()
            .AddForgeMessaging()
            .AddForgeHotReload()
            .AddForgeExport()
            .AddForgeSecurityHeaders()
            .AddForgeDiagnostics();

        return new ForgeCmsBuilder(services);
    }
}
