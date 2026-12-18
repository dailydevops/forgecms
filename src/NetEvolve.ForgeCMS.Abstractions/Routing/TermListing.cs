namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>One page of the published items of a term, see <see cref="IContentRouteIndex.GetTermItemsAsync"/>.</summary>
/// <param name="Title">The display name of the term.</param>
/// <param name="Items">The paths of the items of the requested page and the number of items over all pages.</param>
public sealed record TermListing(string Title, ListedItems Items);
