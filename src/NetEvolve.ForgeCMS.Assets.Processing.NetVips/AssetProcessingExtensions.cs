namespace NetEvolve.ForgeCMS.Assets.Processing.NetVips;

using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>Registration of the NetVips asset processor.</summary>
public static class AssetProcessingExtensions
{
    /// <summary>Registers the libvips based <see cref="IAssetProcessor"/> as a singleton.</summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="configure">Optionally sets the <see cref="AssetProcessingOptions"/>.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    /// <exception cref="ArgumentException">An option is invalid; the host does not start.</exception>
    public static IForgeCmsBuilder AddForgeAssetProcessing(
        this IForgeCmsBuilder builder,
        Action<AssetProcessingOptions>? configure = null
    )
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new AssetProcessingOptions();
        configure?.Invoke(options);
        _ = options.Validated();

        // The factory lets the container dispose the processor.
        builder.Services.TryAddSingleton<IAssetProcessor>(_ => new NetVipsAssetProcessor(options));
        return builder;
    }
}
