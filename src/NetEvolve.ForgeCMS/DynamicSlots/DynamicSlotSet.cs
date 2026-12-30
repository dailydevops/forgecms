namespace NetEvolve.ForgeCMS.DynamicSlots;

using System.Collections.Frozen;

/// <summary>The frozen set of dynamic slots and exportable paths, taken from <see cref="DynamicSlotOptions"/>.</summary>
internal sealed class DynamicSlotSet
{
    private readonly FrozenSet<string> _exportable;

    internal DynamicSlotSet(DynamicSlotOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Slots = [.. options.Slots.Distinct()];
        _exportable = options.ExportablePaths.Select(Normalize).ToFrozenSet(StringComparer.Ordinal);
    }

    internal IReadOnlyList<Type> Slots { get; }

    internal bool IsEmpty => Slots.Count == 0;

    internal bool IsDynamic(Type slot) => Slots.Contains(slot);

    internal bool IsExportable(string address) => _exportable.Contains(Normalize(address));

    private static string Normalize(string address) =>
        address.Length > 1 && address[^1] == '/' ? address[..^1] : address;
}
