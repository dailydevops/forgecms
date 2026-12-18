namespace NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Query for <see cref="IContentStore.QueryAsync"/>.</summary>
/// <remarks>
/// <para>
/// <see cref="Folder"/> restricts the result to the items listed by the section overview of that folder; the
/// overview rules decide, not the file system alone. A folder-filtered query never returns section files
/// (names starting with <c>_</c>, for example <c>_index.md</c>).
/// </para>
/// <list type="bullet">
/// <item><description>Collections with a <c>{path}</c> URL pattern: the pages directly in the folder, plus the <c>index.md</c> page of each sub-folder one level below. A sub-folder without <c>index.md</c> contributes nothing; pages deeper down are not listed.</description></item>
/// <item><description>Collections with a <c>{slug}</c> URL pattern: the collection root is the only overview and lists every page of the collection at any depth. The only valid folder is the collection folder itself; any other folder yields an empty result.</description></item>
/// <item><description>A folder outside the collection yields an empty result.</description></item>
/// </list>
/// </remarks>
public sealed record ContentQuery
{
    /// <summary>Initializes a new instance of the <see cref="ContentQuery"/> class.</summary>
    /// <param name="Collection">The collection to query.</param>
    /// <param name="PageSize">The page size; required, greater than 0.</param>
    /// <param name="IncludeDrafts">Whether drafts are included.</param>
    /// <param name="Sort">The sort order; defaults to <c>Order</c> ascending.</param>
    /// <param name="Page">The 1-based page number; defaults to 1.</param>
    /// <param name="Folder">
    /// The folder whose section overview is listed, or <see langword="null"/> for the whole collection.
    /// </param>
    /// <param name="OwnerId">
    /// Restricts the result to items of this owner (ordinal comparison), or <see langword="null"/> for no restriction.
    /// Items without owner never match a non-<see langword="null"/> value.
    /// </param>
    /// <param name="Language">
    /// Restricts the result to items of this language (a <see cref="Configuration.SiteLanguage.Tag"/>, ordinal), or
    /// <see langword="null"/> for all languages. The folder is the language-neutral folder.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="Page"/> or <paramref name="PageSize"/> is less than 1.</exception>
    public ContentQuery(
        string Collection,
        int PageSize,
        bool IncludeDrafts = false,
        ContentSort? Sort = null,
        int Page = 1,
        ContentPath? Folder = null,
        string? OwnerId = null,
        string? Language = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(Page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(PageSize, 1);

        this.Collection = Collection;
        this.IncludeDrafts = IncludeDrafts;
        this.Sort = Sort ?? new ContentSort(ContentSortField.Order, SortDirection.Ascending);
        this.Page = Page;
        this.PageSize = PageSize;
        this.Folder = Folder;
        this.OwnerId = OwnerId;
        this.Language = Language;
    }

    /// <summary>Gets the collection to query.</summary>
    public string Collection { get; }

    /// <summary>Gets a value indicating whether drafts are included.</summary>
    public bool IncludeDrafts { get; }

    /// <summary>Gets the sort order.</summary>
    public ContentSort Sort { get; }

    /// <summary>Gets the 1-based page number.</summary>
    public int Page { get; }

    /// <summary>Gets the page size.</summary>
    public int PageSize { get; }

    /// <summary>
    /// Gets the folder whose section overview is listed, or <see langword="null"/> for the whole collection.
    /// </summary>
    public ContentPath? Folder { get; }

    /// <summary>
    /// Gets the language the result is restricted to (a <see cref="Configuration.SiteLanguage.Tag"/>), or
    /// <see langword="null"/> for all languages. <see cref="Folder"/> is the language-neutral folder.
    /// </summary>
    public string? Language { get; }

    /// <summary>Gets the owner the result is restricted to, or <see langword="null"/> for no restriction.</summary>
    public string? OwnerId { get; }
}
