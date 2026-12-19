namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>One page of the published items of an author, see <see cref="IContentRouteIndex.GetAuthorItemsAsync"/>.</summary>
/// <param name="Author">The author.</param>
/// <param name="Items">The paths of the items of the requested page and the number of items over all pages.</param>
public sealed record AuthorListing(AuthorSummary Author, ListedItems Items);
