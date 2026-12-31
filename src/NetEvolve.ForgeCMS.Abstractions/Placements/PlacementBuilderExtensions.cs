namespace NetEvolve.ForgeCMS.Abstractions.Placements;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

/// <summary>Registration of site-level placements.</summary>
public static class PlacementBuilderExtensions
{
    /// <summary>
    /// Adds a placement for the site. A placement with the name of a theme placement replaces it; a warning is logged once.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="placement">The placement.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    public static IForgeCmsBuilder AddPlacement(this IForgeCmsBuilder builder, Placement placement)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(placement);

        _ = builder.Services.AddSingleton(new SitePlacement(placement));
        return builder;
    }
}
