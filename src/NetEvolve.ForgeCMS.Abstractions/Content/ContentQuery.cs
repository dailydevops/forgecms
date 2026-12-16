namespace NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Query for <see cref="IContentStore.QueryAsync"/>.</summary>
public sealed record ContentQuery
{
    /// <summary>Default page size.</summary>
    public const int DefaultPageSize = 20;

    /// <summary>Initializes a new instance of the <see cref="ContentQuery"/> class.</summary>
    /// <param name="Collection">The collection to query.</param>
    /// <param name="IncludeDrafts">Whether drafts are included.</param>
    /// <param name="Sort">The sort order; defaults to <c>Order</c> ascending.</param>
    /// <param name="Page">The 1-based page number.</param>
    /// <param name="PageSize">The page size; greater than 0.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="Page"/> or <paramref name="PageSize"/> is less than 1.</exception>
    public ContentQuery(
        string Collection,
        bool IncludeDrafts = false,
        ContentSort? Sort = null,
        int Page = 1,
        int PageSize = DefaultPageSize
    )
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(Page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(PageSize, 1);

        this.Collection = Collection;
        this.IncludeDrafts = IncludeDrafts;
        this.Sort = Sort ?? new ContentSort(ContentSortField.Order, SortDirection.Ascending);
        this.Page = Page;
        this.PageSize = PageSize;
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
}
