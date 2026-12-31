namespace NetEvolve.ForgeCMS.Plugins.Geo;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Settings;

/// <summary>Registration of the GEO plugin.</summary>
public static class GeoExtensions
{
    // The plugin is created by AddForgeCmsPlugin (parameterless) and configured synchronously inside that call; this hands it the options.
    [ThreadStatic]
    private static GeoOptions? current;

    internal static GeoOptions Current => current ?? new GeoOptions();

    /// <summary>
    /// Adds the GEO plugin: the document <c>/llms.txt</c> (site name, description and the published pages by collection, rendered by the
    /// replaceable slot <see cref="LlmsTemplate"/>), a head link to it and the <c>robots.txt</c> groups of AI crawlers.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="configure">Sets the <see cref="GeoOptions"/>, or <see langword="null"/> for the defaults.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    /// <exception cref="ArgumentException">An option is out of range; the host does not start.</exception>
    public static IForgeCmsBuilder AddGeo(this IForgeCmsBuilder builder, Action<GeoOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new GeoOptions();
        configure?.Invoke(options);
        options = options.Validated();

        _ = builder.ConfigureServices(services => services.AddSingleton(options));
        _ = builder.AddSiteSettings<GeoOptions>("geo");
        current = options;
        try
        {
            return builder.AddForgeCmsPlugin<GeoPlugin>();
        }
        finally
        {
            current = null;
        }
    }
}
