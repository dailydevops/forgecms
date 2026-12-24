namespace NetEvolve.ForgeCMS.FlatFile.Content;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.ForgeCMS.FlatFile.Assets;
using NetEvolve.ForgeCMS.FlatFile.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Localization;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.FlatFile.Watching;

/// <summary>Registration of the flat-file stores on the ForgeCMS builder.</summary>
public static class FlatFileBuilderExtensions
{
    /// <summary>
    /// Registers <see cref="FlatFileOptions"/> (bound from <c>ForgeCms</c>, validated at startup), the
    /// <see cref="PathGuard"/> of the content root, <see cref="SiteConfigurationLoader"/> as
    /// <see cref="ISiteConfigurationProvider"/> (loaded when first resolved; an invalid file fails the start) and
    /// <see cref="FlatFileContentStore"/> as <see cref="IContentStore"/> and <see cref="FlatFileContentRouteIndex"/> as
    /// <see cref="IContentRouteIndex"/>. It also registers a <see cref="IProtectedDirectoryProvider"/> that returns the
    /// resolved content root.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="configure">Optional delegate that configures <see cref="FlatFileOptions"/>.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IForgeCmsBuilder AddFlatFileStore(
        this IForgeCmsBuilder builder,
        Action<FlatFileOptions>? configure = null
    )
    {
        ArgumentNullException.ThrowIfNull(builder);

        var services = builder.Services;
        var options = services.AddOptions<FlatFileOptions>().BindConfiguration("ForgeCms").ValidateOnStart();
        if (configure is not null)
        {
            _ = options.Configure(configure);
        }

        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<FlatFileOptions>, FlatFileOptionsValidator>()
        );
        services.TryAddSingleton(sp => new PathGuard(
            FlatFileOptionsValidator.ResolveRoot(sp.GetRequiredService<IOptions<FlatFileOptions>>().Value, sp)
        ));
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IProtectedDirectoryProvider, FlatFileProtectedDirectoryProvider>()
        );
        services.TryAddSingleton(sp =>
        {
            var loader = new SiteConfigurationLoader(
                sp.GetRequiredService<PathGuard>().Root,
                sp.GetRequiredService<ILogger<SiteConfigurationLoader>>(),
                sp.GetService<ReservedPrefixSet>()
            );
            loader.Load();
            return loader;
        });
        services.TryAddSingleton<ISiteConfigurationProvider>(sp => sp.GetRequiredService<SiteConfigurationLoader>());
        // A plain ServiceCollection has no IMeterFactory; AddMetrics registers it once (a host has it already).
        _ = services.AddMetrics();
        services.TryAddSingleton<FlatFileMeters>();
        // A plain ServiceCollection has no ActivitySourceFactory; AddTracing registers it once (a host has it already).
        _ = services.AddTracing();
        services.TryAddSingleton<FlatFileActivities>();
        services.TryAddSingleton<FlatFileContentStore>();
        services.TryAddSingleton<IContentStore>(sp => sp.GetRequiredService<FlatFileContentStore>());
        services.TryAddSingleton<IAssetStore, FlatFileAssetStore>();
        services.TryAddSingleton(sp => new FlatFileContentRouteIndex(
            sp.GetRequiredService<PathGuard>(),
            sp.GetRequiredService<ISiteConfigurationProvider>(),
            sp.GetRequiredService<IOptions<FlatFileOptions>>(),
            sp.GetRequiredService<ILogger<FlatFileContentRouteIndex>>(),
            sp.GetRequiredService<FlatFileContentStore>(),
            sp.GetService<IContentDiagnosticsSink>(),
            sp.GetService<ReservedPrefixSet>(),
            sp.GetRequiredService<FlatFileMeters>(),
            sp.GetRequiredService<FlatFileActivities>()
        ));
        services.TryAddSingleton<IContentRouteIndex>(sp => sp.GetRequiredService<FlatFileContentRouteIndex>());
        ContentRootWatcherRegistration.AddContentRootWatcher(services, configure);
        _ = services.AddForgeFlatFileLocalization();
        return builder;
    }
}
