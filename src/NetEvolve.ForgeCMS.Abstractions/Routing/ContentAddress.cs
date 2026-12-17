namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>The public address of a content item, see <see cref="IContentRouteIndex.GetAddressAsync"/>.</summary>
/// <param name="Address">
/// The site-relative address in exactly the form <see cref="IContentRouteIndex.ResolveAsync"/> accepts: it starts
/// with <c>/</c> and has no trailing slash, except the root <c>/</c>. It is the validated <c>permalink</c> when the
/// item has one, else the address derived from the file path.
/// </param>
/// <param name="IsDraft">Whether the item is a draft. The caller decides whether to link it.</param>
public sealed record ContentAddress(string Address, bool IsDraft);
