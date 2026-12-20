namespace NetEvolve.ForgeCMS.Robots;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Templates;

internal static class ForgeCmsRobotsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeRobots(this IServiceCollection services)
    {
        // The core default sits in the lowest layer: a theme, a plugin or the host replaces it.
        _ = services.Configure<ForgeTemplateOptions>(o =>
            o.CoreDefaults.Add(static r => _ = r.Use<RobotsTemplate, DefaultRobotsTemplate>())
        );

        // Registered when the options are read, so the switch of the host decides; a document of the host at the same address registered later still wins.
        _ = services
            .AddOptions<DocumentOptions>()
            .Configure<IOptions<ForgeCmsOptions>>(
                static (documents, cms) =>
                {
                    if (cms.Value.Robots.Enabled)
                    {
                        documents.Definitions.Add(
                            new DocumentDefinition(
                                RobotsModelFactory.Address,
                                DocumentContentType.Text,
                                typeof(RobotsTemplate),
                                static (sp, ct) => RobotsModelFactory.CreateAsync(sp, ct)
                            )
                        );
                    }
                }
            );
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, RobotsStartup>());
        return services;
    }
}
