namespace NetEvolve.ForgeCMS.Plugins.Comments.Giscus;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Settings;

/// <summary>Registration of the giscus plugin.</summary>
public static class GiscusExtensions
{
    /// <summary>
    /// Adds comments through giscus. A visitor sees a placeholder with the provider name and a "Load comments" button; giscus is requested
    /// only after that click and nothing is stored. The plugin allows <c>script-src</c> and <c>frame-src</c> for <c>https://giscus.app</c> only.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="configure">Sets the <see cref="GiscusOptions"/>.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    /// <exception cref="ArgumentException">A required option is missing or an option is invalid; the host does not start.</exception>
    public static IForgeCmsBuilder AddGiscus(this IForgeCmsBuilder builder, Action<GiscusOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        var options = new GiscusOptions();
        configure(options);
        options = options.Validated();

        _ = builder.ConfigureServices(services => services.AddSingleton(options));
        _ = builder.AddSiteSettings<GiscusOptions>("giscus");
        return builder.AddForgeCmsPlugin<GiscusPlugin>();
    }
}
