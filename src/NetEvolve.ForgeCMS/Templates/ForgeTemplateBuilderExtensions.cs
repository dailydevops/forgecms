namespace NetEvolve.ForgeCMS.Templates;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

/// <summary>Template registration on the ForgeCMS builder.</summary>
public static class ForgeTemplateBuilderExtensions
{
    /// <summary>Renders <typeparamref name="TSlot"/> with <typeparamref name="TComponent"/>. The last registration wins.</summary>
    /// <typeparam name="TSlot">The slot type.</typeparam>
    /// <typeparam name="TComponent">The replacement; it inherits the slot, which ties both to the same model.</typeparam>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    public static IForgeCmsBuilder ReplaceTemplate<TSlot, TComponent>(this IForgeCmsBuilder builder)
        where TSlot : ComponentBase
        where TComponent : TSlot
    {
        ArgumentNullException.ThrowIfNull(builder);

        _ = builder.Services.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(r => r.Use<TSlot, TComponent>()));
        return builder;
    }
}
