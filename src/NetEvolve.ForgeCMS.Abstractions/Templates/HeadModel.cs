namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// Model of <see cref="Head"/>. Every member has an empty default. The core fills the members that apply to the page it renders
/// (see <see cref="HeadPageKind"/>); text is plain: trimmed, free of control characters, whitespace collapsed and cut at a
/// text element boundary, never encoded for an output format (the contribution encodes what it writes). Every address is
/// absolute <c>http</c> or <c>https</c>, built from the base address of the site.
/// </summary>
public sealed record HeadModel : ForgeModel
{
    /// <summary>Gets the page title without a site name suffix, at most 200 characters. The core never leaves it empty; the default of a model it did not fill is empty.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>Gets the site title, at most 200 characters.</summary>
    public string SiteName { get; init; } = string.Empty;

    /// <summary>Gets the language of the page as a BCP 47 tag, the same as <see cref="SiteLayoutModel.Language"/>.</summary>
    public string Language { get; init; } = string.Empty;

    /// <summary>Gets the kind of page.</summary>
    public HeadPageKind Kind { get; init; }

    /// <summary>
    /// Gets the self-referencing address of the page, or <see langword="null"/> for a page without a public address (not-found page,
    /// search page, preview). A listing carries the address of the page of the listing. It is not the canonical address:
    /// <see cref="CanonicalUrl"/> keeps its meaning.
    /// </summary>
    public Uri? Url { get; init; }

    /// <summary>Gets the image of the page (front matter <c>image</c>, the avatar on an author page), or <see langword="null"/>.</summary>
    public Uri? Image { get; init; }

    /// <summary>Gets the date of the last modification (front matter <c>updated</c>), or <see langword="null"/>.</summary>
    public DateTimeOffset? Modified { get; init; }

    /// <summary>Gets a value indicating whether the page shows unpublished content (a preview). A contribution should keep such a page out of search engines.</summary>
    public bool IsDraft { get; init; }

    /// <summary>Gets the canonical address, or <see langword="null"/>.</summary>
    public Uri? CanonicalUrl { get; init; }

    /// <summary>Gets the page description, or <see langword="null"/>.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the alternate language versions for <c>hreflang</c>.</summary>
    public IReadOnlyList<AlternateLink> Alternates { get; init; } = [];

    /// <summary>Gets the feed autodiscovery links.</summary>
    public IReadOnlyList<FeedLink> Feeds { get; init; } = [];

    /// <summary>Gets the breadcrumb trail, outermost first.</summary>
    public IReadOnlyList<NavigationItem> Breadcrumbs { get; init; } = [];

    /// <summary>Gets the publication date, or <see langword="null"/>.</summary>
    public DateTimeOffset? Published { get; init; }

    /// <summary>Gets the kind of terms of a term page or term overview (<see cref="HeadPageKind.TermPage"/>, <see cref="HeadPageKind.TermOverview"/>), or <see langword="null"/> for every other page.</summary>
    public TermKind? Term { get; init; }

    /// <summary>Gets the author names.</summary>
    public IReadOnlyList<string> Authors { get; init; } = [];
}
