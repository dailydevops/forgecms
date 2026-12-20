namespace NetEvolve.ForgeCMS.Authors;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;

internal static class ForgeCmsAuthorsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeAuthors(this IServiceCollection services)
    {
        // The core default of the author overview sits in the lowest layer: a theme, a plugin or the host overrides it.
        _ = services.Configure<ForgeTemplateOptions>(o =>
            o.CoreDefaults.Add(static r => _ = r.Use<AuthorOverview, DefaultAuthorOverview>())
        );
        return services;
    }
}
