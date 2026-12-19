namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>An author with a page, as the index knows the profile: only what may be published.</summary>
/// <param name="Id">The identifier as it appears in the address.</param>
/// <param name="Name">The display name, plain text of at most 100 characters.</param>
/// <param name="Bio">The introduction as plain text of at most 1,000 characters, or <see langword="null"/>.</param>
/// <param name="Avatar">The image as a site-relative address, or <see langword="null"/>.</param>
/// <param name="Links">The <c>http</c> and <c>https</c> links of the profile; empty when there are none.</param>
/// <param name="Count">The number of published, publicly addressable items that name the author.</param>
public sealed record AuthorSummary(
    string Id,
    string Name,
    string? Bio,
    Uri? Avatar,
    IReadOnlyList<AuthorLink> Links,
    int Count
);
