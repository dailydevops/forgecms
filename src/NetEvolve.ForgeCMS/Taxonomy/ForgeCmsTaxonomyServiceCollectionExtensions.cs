namespace NetEvolve.ForgeCMS.Taxonomy;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;

internal static class ForgeCmsTaxonomyServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeTaxonomy(this IServiceCollection services)
    {
        // Until the registration layers of the plugin API exist: the core default of the term overview is registered only
        // when neither the theme nor the host did. PostConfigure runs after every Configure, whatever the call order was,
        // so the check sees all other registrations.
        _ = services.PostConfigure<ForgeTemplateOptions>(o =>
            o.Registrations.Add(r =>
            {
                if (r is IForgeTemplateResolver resolver && resolver.Resolve(typeof(TermOverview)) is null)
                {
                    _ = r.Use<TermOverview, DefaultTermOverview>();
                }
            })
        );
        return services;
    }
}
