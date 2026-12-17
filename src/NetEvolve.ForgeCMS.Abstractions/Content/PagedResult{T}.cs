namespace NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>One page of a result set.</summary>
/// <typeparam name="T">The item type.</typeparam>
public sealed record PagedResult<T>
{
    /// <summary>Initializes a new instance of the <see cref="PagedResult{T}"/> class.</summary>
    /// <param name="Items">The items of this page.</param>
    /// <param name="TotalCount">The total number of items over all pages; not negative.</param>
    /// <param name="Page">The 1-based page number.</param>
    /// <param name="PageSize">The page size; greater than 0.</param>
    /// <exception cref="ArgumentOutOfRangeException">A numeric argument is out of range.</exception>
    public PagedResult(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
    {
        ArgumentNullException.ThrowIfNull(Items);
        ArgumentOutOfRangeException.ThrowIfNegative(TotalCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(Page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(PageSize, 1);

        this.Items = Items;
        this.TotalCount = TotalCount;
        this.Page = Page;
        this.PageSize = PageSize;
    }

    /// <summary>Gets the items of this page.</summary>
    public IReadOnlyList<T> Items { get; }

    /// <summary>Gets the total number of items over all pages.</summary>
    public int TotalCount { get; }

    /// <summary>Gets the 1-based page number.</summary>
    public int Page { get; }

    /// <summary>Gets the page size.</summary>
    public int PageSize { get; }
}
