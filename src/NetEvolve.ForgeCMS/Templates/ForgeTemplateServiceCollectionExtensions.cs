namespace NetEvolve.ForgeCMS.Templates;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Template registration on the service collection.</summary>
public static class ForgeTemplateServiceCollectionExtensions
{
    /// <summary>Renders <typeparamref name="TSlot"/> with <typeparamref name="TComponent"/>. The last registration wins.</summary>
    /// <typeparam name="TSlot">The slot type.</typeparam>
    /// <typeparam name="TComponent">The replacement; it inherits the slot, which ties both to the same model.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The same <paramref name="services"/> instance.</returns>
    public static IServiceCollection ReplaceTemplate<TSlot, TComponent>(this IServiceCollection services)
        where TSlot : ComponentBase
        where TComponent : TSlot
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(r => r.Use<TSlot, TComponent>()));
    }
}
