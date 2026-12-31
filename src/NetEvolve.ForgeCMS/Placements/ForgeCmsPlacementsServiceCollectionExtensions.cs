namespace NetEvolve.ForgeCMS.Placements;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Placements;

internal static class ForgeCmsPlacementsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgePlacements(this IServiceCollection services)
    {
        services.TryAddSingleton<IPlacementCatalog, PlacementCatalog>();
        return services;
    }
}
