namespace NetEvolve.ForgeCMS.Abstractions.Templates;

using Microsoft.AspNetCore.Components;

/// <summary>Maps slot types to component types. The last registration for a slot wins.</summary>
public interface IForgeTemplateRegistry
{
    /// <summary>Uses <typeparamref name="TComponent"/> to render <typeparamref name="TSlot"/>.</summary>
    /// <typeparam name="TSlot">The slot type.</typeparam>
    /// <typeparam name="TComponent">The component; it must inherit the slot, which ties both to the same model.</typeparam>
    /// <returns>The registry, for chaining.</returns>
    IForgeTemplateRegistry Use<TSlot, TComponent>()
        where TSlot : ComponentBase
        where TComponent : TSlot;
}
