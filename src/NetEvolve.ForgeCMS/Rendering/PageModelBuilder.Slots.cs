namespace NetEvolve.ForgeCMS.Rendering;

using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Abstractions.Templates;

internal sealed partial class PageModelBuilder
{
    /// <summary>The slots <see cref="BuildSlotAsync"/> can provide a model for: the layout and its parts and the content slot of a page.</summary>
    internal static readonly IReadOnlyList<Type> BuildableSlots =
    [
        typeof(SiteLayout),
        typeof(Header),
        typeof(Sidebar),
        typeof(Footer),
        typeof(PageLayout),
        typeof(PostLayout),
        typeof(PostList),
        typeof(TermOverview),
        typeof(AuthorPage),
        typeof(AuthorOverview),
        typeof(NotFound),
        typeof(SearchResults),
    ];

    /// <summary>
    /// Rebuilds the model of one slot of a page for the fill of a dynamic slot, and no more than that slot needs: the menus
    /// for a layout part, the content of the page for the content slot, everything for the layout itself. Nothing is cached.
    /// </summary>
    /// <returns>The model, or <see langword="null"/> when the page has no such slot.</returns>
    internal async ValueTask<ForgeModel?> BuildSlotAsync(
        Type slot,
        RenderTarget target,
        bool withSearch,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (slot == typeof(SiteLayout))
        {
            return await BuildAsync(target, ct, withSearch: withSearch).ConfigureAwait(false);
        }

        var site = configuration.Current;
        var language = AddressLanguage(target, site);
        if (slot == typeof(Header) || slot == typeof(Sidebar) || slot == typeof(Footer))
        {
            var (header, footer, sidebar) = await MenusAsync(site, language, ct).ConfigureAwait(false);
            return slot == typeof(Header) ? new HeaderModel(site.Title, header)
                : slot == typeof(Sidebar) ? new SidebarModel(sidebar)
                : new FooterModel(site.Title, footer);
        }

        var (_, _, content, _) = await PartsAsync(target, site, language, null, ct).ConfigureAwait(false);
        return content.Target is SlotCall call && call.Slot == slot ? call.Model : null;
    }
}
