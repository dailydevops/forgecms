namespace NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>Registration of the Kroki plugin.</summary>
public static class KrokiExtensions
{
    /// <summary>
    /// Renders fenced code blocks of the configured diagram languages to inline SVG through a Kroki service, once per content version
    /// (the SVG is part of the cached Markdown fragment; no client JavaScript). When the service fails, the source stays visible and a
    /// warning is logged. Only <see cref="KrokiOptions.BaseUrl"/> is ever requested.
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
        options = options.Validated();

        return builder.ConfigureServices(services =>
        {
            _ = services.AddSingleton(options);
            _ = services.AddHttpClient(KrokiOptions.HttpClientName);
            services.TryAddEnumerable(
                ServiceDescriptor.Singleton<IMarkdownPipelineConfigurator, KrokiDiagramConfigurator>()
            );
        });
    }
}
