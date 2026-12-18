namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>A term of the overview, see <see cref="IContentRouteIndex.GetTermsAsync"/>.</summary>
/// <param name="Slug">The address form of the term.</param>
/// <param name="Name">The display name of the term.</param>
/// <param name="Count">The number of published items with the term; at least 1.</param>
public sealed record TermSummary(string Slug, string Name, int Count);
