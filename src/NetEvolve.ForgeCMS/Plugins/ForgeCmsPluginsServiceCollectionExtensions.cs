namespace NetEvolve.ForgeCMS.Plugins;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Markdown.Directives;
using NetEvolve.ForgeCMS.SecurityHeaders;

internal static class ForgeCmsPluginsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgePlugins(this IServiceCollection services)
    {
        _ = services.AddLogging();
        _ = services.AddOptions<ForgePluginOptions>().ValidateOnStart();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<ForgePluginOptions>, PluginConflictValidator>()
        );
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IPostConfigureOptions<DirectiveOptions>, PluginDirectiveApplier>()
        );
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IPostConfigureOptions<SecurityHeaderOptions>, PluginSourceApplier>()
        );
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IPostConfigureOptions<DocumentOptions>, PluginDocumentApplier>()
        );
        services.TryAddSingleton<IHeadContributionRenderer, HeadContributionRenderer>();
        return services;
    }

    // After every Configure call of the host, so a directive of the host with the same name stays: the host layer wins.
    private sealed class PluginDirectiveApplier(IEnumerable<ForgePluginRegistration> plugins)
        : IPostConfigureOptions<DirectiveOptions>
    {
        public void PostConfigure(string? name, DirectiveOptions options)
        {
            foreach (var plugin in ForgePluginSet.Ordered(plugins))
            {
                foreach (var directive in plugin.Directives)
                {
                    if (options.Registrations.ContainsKey(directive.Name))
                    {
                        continue;
                    }

                    try
                    {
                        options.Registrations[directive.Name] = DirectiveRegistration.Create(
                            directive.Name,
                            directive.Slot
                        );
                    }
                    catch (ArgumentException)
                    {
                        // Reported by PluginConflictValidator, which stops the start.
                    }
                }
            }
        }
    }

    // After the Configure calls of the core and the host, so the registry sees every document and reports a collision (plugins never replace).
    private sealed class PluginDocumentApplier(IEnumerable<ForgePluginRegistration> plugins)
        : IPostConfigureOptions<DocumentOptions>
    {
        public void PostConfigure(string? name, DocumentOptions options)
        {
            foreach (var plugin in ForgePluginSet.Ordered(plugins))
            {
                foreach (var document in plugin.Documents)
                {
                    options.Definitions.Add(
                        new DocumentDefinition(
                            document.Address,
                            (DocumentContentType)(int)document.ContentType,
                            document.Slot,
                            document.CreateModel,
                            plugin.Name
                        )
                    );
                }
            }
        }
    }

    // The sources only grow the policy; every one is a validated exact https origin in an allowed directive.
    private sealed class PluginSourceApplier(IEnumerable<ForgePluginRegistration> plugins)
        : IPostConfigureOptions<SecurityHeaderOptions>
    {
        public void PostConfigure(string? name, SecurityHeaderOptions options)
        {
            foreach (var plugin in ForgePluginSet.Ordered(plugins))
            {
                foreach (var source in plugin.ContentSecurityPolicySources)
                {
                    var list = source.Directive switch
                    {
                        ForgeContentSecurityPolicyDirective.ImageSource => options.ImageSources,
                        ForgeContentSecurityPolicyDirective.FontSource => options.FontSources,
                        ForgeContentSecurityPolicyDirective.MediaSource => options.MediaSources,
                        ForgeContentSecurityPolicyDirective.ConnectSource => options.ConnectSources,
                        ForgeContentSecurityPolicyDirective.FrameSource => options.FrameSources,
                        ForgeContentSecurityPolicyDirective.ScriptSource => options.ScriptSources,
                        _ => null,
                    };
                    if (list is not null && !list.Contains(source.Source, StringComparer.Ordinal))
                    {
                        list.Add(source.Source);
                    }
                }
            }
        }
    }
}
