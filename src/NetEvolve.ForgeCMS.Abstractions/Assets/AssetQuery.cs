namespace NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Query for <see cref="IAssetStore.ListAsync"/>.</summary>
public sealed record AssetQuery
{
    /// <summary>Initializes a new instance of the <see cref="AssetQuery"/> class.</summary>
    /// <param name="PageSize">The page size; required, greater than 0.</param>
    /// <param name="PathPrefix">Only assets whose path starts with this prefix (ordinal), or <see langword="null"/> for all.</param>
    /// <param name="ContentType">Only assets with exactly this media type, or <see langword="null"/> for all. The whole media type is compared ordinally and ignoring case; there is no prefix match and no wildcard.</param>
    /// <param name="Page">The 1-based page number; defaults to 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="Page"/> or <paramref name="PageSize"/> is less than 1.</exception>
    public AssetQuery(int PageSize, string? PathPrefix = null, string? ContentType = null, int Page = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(Page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(PageSize, 1);

        this.PathPrefix = PathPrefix;
        this.ContentType = ContentType;
        this.Page = Page;
        this.PageSize = PageSize;
    }

    /// <summary>Gets the path prefix filter.</summary>
    public string? PathPrefix { get; }

    /// <summary>Gets the media type filter (whole media type, ordinal, case-insensitive; no prefix match, no wildcards).</summary>
    public string? ContentType { get; }

    /// <summary>Gets the 1-based page number.</summary>
    public int Page { get; }

    /// <summary>Gets the page size.</summary>
    public int PageSize { get; }
}
