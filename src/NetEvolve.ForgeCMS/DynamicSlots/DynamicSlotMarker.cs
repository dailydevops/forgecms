namespace NetEvolve.ForgeCMS.DynamicSlots;

/// <summary>The placeholder a dynamic slot leaves in the cached page: an HTML comment that names the slot.</summary>
internal static class DynamicSlotMarker
{
    private const string Prefix = "<!--forge:dynamic:";

    internal static string Of(Type slot) => $"{Prefix}{slot.FullName}-->";

    /// <summary>Tells whether the page bytes hold a placeholder.</summary>
    internal static bool IsPresent(ReadOnlySpan<byte> body) => body.IndexOf("<!--forge:dynamic:"u8) >= 0;
}
