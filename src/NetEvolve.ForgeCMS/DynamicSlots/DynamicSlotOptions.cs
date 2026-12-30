namespace NetEvolve.ForgeCMS.DynamicSlots;

/// <summary>Settings of the slots that are rendered on every request inside a cached page.</summary>
public sealed class DynamicSlotOptions
{
    /// <summary>Gets the slot types rendered per request; add to it with <c>MarkDynamic&lt;TSlot&gt;()</c>.</summary>
    public IList<Type> Slots { get; } = [];

    /// <summary>
    /// Gets the site addresses (for example <c>/about</c>) of the pages with a dynamic slot that the static export may write.
    /// Such a page is exported with the dynamic slots rendered once, at export time. Any other page with a dynamic slot
    /// makes the export report it as failed. A trailing slash does not matter.
    /// </summary>
    public IList<string> ExportablePaths { get; } = [];
}
