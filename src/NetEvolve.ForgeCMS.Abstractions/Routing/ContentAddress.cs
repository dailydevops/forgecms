namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>The public address of a content item, see <see cref="IContentRouteIndex.GetAddressAsync"/>.</summary>
/// <param name="Address">
/// The site-relative address in its canonical form, see <see cref="IContentRouteIndex"/>: it starts with <c>/</c>
/// and ends with a slash when the item is a page from an <c>index.md</c> (a folder), not when it is a single file. It
/// is the validated <c>permalink</c> when the item has one, else the address derived from the file path.
/// </param>
/// <param name="IsDraft">Whether the item is a draft. The caller decides whether to link it.</param>
public sealed record ContentAddress(string Address, bool IsDraft);
