namespace NetEvolve.ForgeCMS.Templates;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Markdown.Directives;
using NetEvolve.ForgeCMS.Plugins;

internal static class ForgeCmsTemplatesServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeTemplates(this IServiceCollection services)
    {
        _ = services.AddOptions<ForgeTemplateOptions>().ValidateOnStart();
        services.TryAddSingleton<IValidateOptions<ForgeTemplateOptions>, MissingSlotsValidator>();
        services.TryAddSingleton(sp =>
        {
            var registry = Build(
                sp.GetRequiredService<IOptions<ForgeTemplateOptions>>().Value,
                sp.GetServices<ForgePluginRegistration>()
            );
            registry.Freeze();
            return registry;
        });
        services.TryAddSingleton<IForgeTemplateRegistry>(sp => sp.GetRequiredService<ForgeTemplateRegistry>());
        services.TryAddSingleton<IForgeTemplateResolver>(sp => sp.GetRequiredService<ForgeTemplateRegistry>());
        return services;
    }

    /// <summary>Applies the layers in order: core defaults, theme, plugins by name, host. The later layer wins.</summary>
    internal static ForgeTemplateRegistry Build(
        ForgeTemplateOptions options,
        IEnumerable<ForgePluginRegistration>? plugins = null
    )
    {
        var registry = new ForgeTemplateRegistry();
        foreach (var registration in options.CoreDefaults.Concat(options.ThemeRegistrations))
        {
            registration(registry);
        }

        foreach (var plugin in ForgePluginSet.Ordered(plugins ?? []))
        {
            foreach (var template in plugin.Templates)
            {
                registry.Use(template.Slot, template.Component);
            }
        }

        foreach (var registration in options.Registrations)
        {
            registration(registry);
        }

        return registry;
    }

    private sealed class MissingSlotsValidator(
        IOptions<DirectiveOptions> directives,
        IEnumerable<ForgePluginRegistration> plugins
    ) : IValidateOptions<ForgeTemplateOptions>
    {
        public ValidateOptionsResult Validate(string? name, ForgeTemplateOptions options)
        {
            var registry = Build(options, plugins);
            var failures = new List<string>();
            var missing = registry.MissingSlots();
            if (missing.Count > 0)
            {
                failures.Add(
                    $"No component is registered for the slots: {string.Join(", ", missing.Select(s => s.Name))}."
                );
            }

            var unresolved = directives
                .Value.Registrations.Values.Where(d => registry.Resolve(d.Slot) is null)
                .OrderBy(d => d.Name, StringComparer.Ordinal)
                .Select(d => $"'{d.Name}' (slot {d.Slot.Name})")
                .ToList();
            if (unresolved.Count > 0)
            {
                failures.Add(
                    $"No component is registered for the slot of the directives: {string.Join(", ", unresolved)}. "
                        + "A directive type passed to AddDirective must be a slot class deriving from ForgeDirective<TModel>, "
                        + "and a component inheriting it must be registered with ReplaceTemplate<TSlot, TComponent>()."
                );
            }

            return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }
    }
}
