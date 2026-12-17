namespace NetEvolve.ForgeCMS.Markdown.Directives;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Abstractions.Templates;

internal static class ForgeCmsDirectivesServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeMarkdownDirectives(this IServiceCollection services)
    {
        _ = services.AddLogging();
        _ = services.AddOptions<DirectiveOptions>();
        _ = services.Configure<DirectiveOptions>(o =>
            o.Registrations.TryAdd("note", DirectiveRegistration.Create("note", typeof(NoteDirective)))
        );
        services.TryAddSingleton(sp => new DirectiveRegistry(sp.GetRequiredService<IOptions<DirectiveOptions>>()));
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IMarkdownPipelineConfigurator, DirectivePipelineConfigurator>()
        );
        return services;
    }
}
