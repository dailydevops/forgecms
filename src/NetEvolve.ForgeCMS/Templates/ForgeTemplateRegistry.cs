namespace NetEvolve.ForgeCMS.Templates;

using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Maps slot types to component types. The last registration wins; after <see cref="Freeze"/> it is read-only.</summary>
public sealed class ForgeTemplateRegistry : IForgeTemplateRegistry
{
    private static readonly Type[] AllSlots =
    [
        .. typeof(IForgeTemplateRegistry)
            .Assembly.GetExportedTypes()
            .Where(t => t is { IsAbstract: true, IsGenericType: false } && IsSlot(t)),
    ];

    private readonly Dictionary<Type, Type> _map = [];
    private bool _frozen;

    private static bool IsSlot(Type type)
    {
        for (var b = type.BaseType; b is not null; b = b.BaseType)
        {
            if (b.IsGenericType && b.GetGenericTypeDefinition() == typeof(ForgeTemplate<>))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc />
    public IForgeTemplateRegistry Use<TSlot, TComponent>()
        where TSlot : ComponentBase
        where TComponent : TSlot
    {
        if (_frozen)
        {
            throw new InvalidOperationException("The template registry is frozen after startup.");
        }

        _map[typeof(TSlot)] = typeof(TComponent);
        return this;
    }

    /// <summary>Makes the registry read-only.</summary>
    public void Freeze() => _frozen = true;

    /// <summary>Gets the component registered for a slot.</summary>
    /// <param name="slot">The slot type.</param>
    /// <returns>The component type, or <see langword="null"/> when none is registered.</returns>
    public Type? Resolve(Type slot) => _map.GetValueOrDefault(slot);

    /// <summary>Gets the slot types of the contracts that have no component.</summary>
    /// <returns>The missing slot types.</returns>
    public IReadOnlyList<Type> MissingSlots() => [.. AllSlots.Where(s => !_map.ContainsKey(s))];
}
