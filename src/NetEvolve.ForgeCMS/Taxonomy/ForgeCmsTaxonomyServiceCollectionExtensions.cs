namespace NetEvolve.ForgeCMS.Taxonomy;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;

internal static class ForgeCmsTaxonomyServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeTaxonomy(this IServiceCollection services)
    {
        // The core default of the term overview sits in the lowest layer: a theme, a plugin or the host overrides it.
        _ = services.Configure<ForgeTemplateOptions>(o =>
            o.CoreDefaults.Add(static r => _ = r.Use<TermOverview, DefaultTermOverview>())
        );
        return services;
    }
}
