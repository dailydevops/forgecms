namespace NetEvolve.ForgeCMS.Rendering;

using NetEvolve.ForgeCMS.Abstractions.Templates;

internal sealed partial class PageModelBuilder
{
    /// <summary>
    /// Rebuilds the model of one slot of a page for the fill of a dynamic slot: the layout parts and the content slot of the
    /// page. Nothing is cached.
    /// </summary>
    /// <returns>The model, or <see langword="null"/> when the page model does not hold one for the slot.</returns>
    internal async ValueTask<ForgeModel?> BuildSlotAsync(Type slot, RenderTarget target, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var layout = await BuildAsync(target, ct, withSearch: false).ConfigureAwait(false);
        return slot switch
        {
            _ when slot == typeof(SiteLayout) => layout,
            _ when slot == typeof(Header) => layout.Header,
            _ when slot == typeof(Sidebar) => layout.Sidebar,
            _ when slot == typeof(Footer) => layout.Footer,
            _ when layout.Content.Target is SlotCall call && call.Slot == slot => call.Model,
            _ => null,
        };
    }
}
