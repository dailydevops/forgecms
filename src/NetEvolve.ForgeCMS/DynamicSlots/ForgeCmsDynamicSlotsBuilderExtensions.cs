namespace NetEvolve.ForgeCMS.DynamicSlots;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

/// <summary>Registration of dynamic slots on the ForgeCMS builder.</summary>
public static class ForgeCmsDynamicSlotsBuilderExtensions
{
    /// <summary>
    /// Renders <typeparamref name="TSlot"/> on every request: the cached page holds a placeholder that is replaced by the
    /// rendered slot, without JavaScript. The model of the slot is rebuilt for the request; this works for the slots the page
    /// model provides directly (the layout parts and the content slot of a page).
    /// </summary>
    /// <typeparam name="TSlot">The slot type, for example <c>Footer</c>.</typeparam>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    public static IForgeCmsBuilder MarkDynamic<TSlot>(this IForgeCmsBuilder builder)
        where TSlot : ComponentBase
    {
        ArgumentNullException.ThrowIfNull(builder);

        _ = builder.Services.Configure<DynamicSlotOptions>(o => o.Slots.Add(typeof(TSlot)));
        return builder;
    }
}
