namespace NetEvolve.ForgeCMS.Plugins.Seo;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Settings;

/// <summary>Registration of the SEO plugin.</summary>
public static class SeoExtensions
{
    // The plugin is created by AddForgeCmsPlugin (parameterless) and configured synchronously inside that call; this hands it the options.
    [ThreadStatic]
    private static SeoOptions? current;

    internal static SeoOptions Current => current ?? new SeoOptions();

    /// <summary>
    /// Adds the SEO plugin: description, Open Graph and Twitter card tags, JSON-LD, feed links and <c>noindex</c> in the head, and the
    /// <c>robots.txt</c> rules. It writes only from the head data of the core and no script or third-party resource.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="configure">Sets the <see cref="SeoOptions"/>, or <see langword="null"/> for the defaults.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    /// <exception cref="ArgumentException">An option is out of range; the host does not start.</exception>
    public static IForgeCmsBuilder AddSeo(this IForgeCmsBuilder builder, Action<SeoOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new SeoOptions();
        configure?.Invoke(options);
        options = options.Validated();

        _ = builder.ConfigureServices(services =>
        {
            _ = services.AddSingleton(options);
            _ = services.AddSingleton(sp => new SeoDiagnostics(sp.GetService<IContentDiagnosticsSink>()));
            _ = services.AddSingleton(sp => new SeoImages(
                options,
                sp.GetRequiredService<SeoDiagnostics>(),
                sp.GetService<NetEvolve.ForgeCMS.Abstractions.Configuration.ISiteConfigurationProvider>()
            ));
        });
        _ = builder.AddSiteSettings<SeoOptions>("seo");
        current = options;
        try
        {
            return builder.AddForgeCmsPlugin<SeoPlugin>();
        }
        finally
        {
            current = null;
        }
    }
}
