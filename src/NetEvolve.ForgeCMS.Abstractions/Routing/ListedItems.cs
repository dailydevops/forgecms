namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>One page of the publicly listed items of an overview, see <see cref="IContentRouteIndex.GetListedItemsAsync"/>.</summary>
/// <param name="Paths">The content paths of the items of the requested page, in the requested order.</param>
/// <param name="TotalCount">The number of listed items over all pages, not the number of <paramref name="Paths"/>.</param>
public sealed record ListedItems(IReadOnlyList<ContentPath> Paths, int TotalCount);
