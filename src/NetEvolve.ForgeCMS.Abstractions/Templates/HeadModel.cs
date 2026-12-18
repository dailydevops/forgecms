namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="Head"/>. Every member is optional and has an empty default.</summary>
public sealed record HeadModel : ForgeModel
{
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

    /// <summary>Gets the author names.</summary>
    public IReadOnlyList<string> Authors { get; init; } = [];
}
