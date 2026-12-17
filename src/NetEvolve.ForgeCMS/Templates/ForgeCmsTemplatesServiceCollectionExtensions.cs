namespace NetEvolve.ForgeCMS.Templates;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Templates;

internal static class ForgeCmsTemplatesServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeTemplates(this IServiceCollection services)
    {
        _ = services.AddOptions<ForgeTemplateOptions>().ValidateOnStart();
        services.TryAddSingleton<IValidateOptions<ForgeTemplateOptions>, MissingSlotsValidator>();
        services.TryAddSingleton(sp =>
        {
            var registry = Build(sp.GetRequiredService<IOptions<ForgeTemplateOptions>>().Value);
            registry.Freeze();
            return registry;
        });
        services.TryAddSingleton<IForgeTemplateRegistry>(sp => sp.GetRequiredService<ForgeTemplateRegistry>());
        services.TryAddSingleton<IForgeTemplateResolver>(sp => sp.GetRequiredService<ForgeTemplateRegistry>());
        return services;
    }

    internal static ForgeTemplateRegistry Build(ForgeTemplateOptions options)
    {
        var registry = new ForgeTemplateRegistry();
        foreach (var registration in options.Registrations)
        {
            registration(registry);
        }

        return registry;
    }

    private sealed class MissingSlotsValidator : IValidateOptions<ForgeTemplateOptions>
    {
        public ValidateOptionsResult Validate(string? name, ForgeTemplateOptions options)
        {
            var missing = Build(options).MissingSlots();
            return missing.Count == 0
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail(
                    $"No component is registered for the slots: {string.Join(", ", missing.Select(s => s.Name))}."
                );
        }
    }
}
