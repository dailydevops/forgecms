namespace NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>Registration of the Kroki plugin.</summary>
public static partial class KrokiExtensions
{
    /// <summary>
    /// Renders fenced code blocks of the configured diagram languages to inline SVG through a Kroki service, once per content version
    /// (the SVG is part of the cached Markdown fragment; no client JavaScript). When the service fails, the source stays visible and a
    /// warning is logged; after a transient failure (no connection, timeout, 408, 429 or 5xx) nothing is cached and the service is
    /// asked again after 30 seconds. Only <see cref="KrokiOptions.BaseUrl"/> is ever requested.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="configure">Optionally sets the <see cref="KrokiOptions"/>.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    /// <exception cref="ArgumentException">An option is invalid; the host does not start.</exception>
    public static IForgeCmsBuilder AddKroki(this IForgeCmsBuilder builder, Action<KrokiOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new KrokiOptions();
        configure?.Invoke(options);
        _ = options.Validated();

        return builder.ConfigureServices(services =>
        {
            _ = services.AddSingleton(sp => Resolve(options, sp));
            services.TryAddSingleton(TimeProvider.System);
            _ = services.AddHttpClient(KrokiOptions.HttpClientName);
            services.TryAddEnumerable(
                ServiceDescriptor.Singleton<IMarkdownPipelineConfigurator, KrokiDiagramConfigurator>()
            );
        });
    }

    // Precedence: explicit BaseUrl, then the Aspire service discovery key, then the default (with one warning, as the options exist once).
    private static KrokiOptions Resolve(KrokiOptions options, IServiceProvider services)
    {
        if (options.IsBaseUrlExplicit)
        {
            return options;
        }

        var configured = services.GetService<IConfiguration>()?["services:kroki:http:0"];
        if (Uri.TryCreate(configured, UriKind.Absolute, out var url))
        {
            options.BaseUrl = url;
            return options.Validated();
        }

        if (services.GetService<ILoggerFactory>() is { } factory)
        {
            LogDefaultUsed(
                factory.CreateLogger("NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki"),
                KrokiOptions.DefaultBaseUrl
            );
        }

        return options;
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Neither KrokiOptions.BaseUrl nor the configuration key services:kroki:http:0 is set; using {BaseUrl}, which does not resolve without service discovery (the plugin sends synchronously)."
    )]
    private static partial void LogDefaultUsed(ILogger logger, Uri baseUrl);
}
