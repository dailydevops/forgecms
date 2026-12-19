namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS.Search;

internal static class SearchIndexBuildTestExtensions
{
    /// <summary>Leaves out the hosted service that builds the search index in the background.</summary>
    internal static IServiceCollection WithoutSearchIndexBuild(this IServiceCollection services)
    {
        foreach (
            var descriptor in services
                .Where(d =>
                    d.ServiceType == typeof(IHostedService)
                    && d.ImplementationFactory is Func<IServiceProvider, SearchIndexer>
                )
                .ToList()
        )
        {
            _ = services.Remove(descriptor);
        }

        return services;
    }
}
