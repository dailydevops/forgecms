namespace NetEvolve.ForgeCMS.Abstractions.Configuration;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Definition of a content collection.</summary>
public sealed record CollectionDefinition
{
    /// <summary>Gets the collection name.</summary>
    public string Name { get; }

    /// <summary>Gets the relative, forward-slash separated content folder.</summary>
    public string Folder { get; }

    /// <summary>
    /// Gets the URL pattern. It starts with <c>/</c> and contains exactly one placeholder, either
    /// <c>{path}</c> or <c>{slug}</c>.
    /// </summary>
    public UrlPattern UrlPattern { get; }

    /// <summary>Gets the sort order, or <see langword="null"/> when none is defined.</summary>
    public ContentSort? Sort { get; }

    /// <summary>Gets the default slot name, for example <c>PageLayout</c>.</summary>
    public string DefaultSlot { get; }

    /// <summary>Gets the places where the collection is linked. Defaults to <see cref="ListingPlaces.None"/>.</summary>
    public ListingPlaces Listed { get; }

    /// <summary>The default page size, used when a collection defines none.</summary>
    public const int DefaultPageSize = 20;

    /// <summary>The maximum page size.</summary>
    public const int MaxPageSize = 100;

    /// <summary>Gets the page size, from 1 to <see cref="MaxPageSize"/>. Overviews are always paged.</summary>
    public int PageSize { get; }

    /// <summary>Gets the URL form of the follow-up pages. Defaults to <see cref="PagingStyle.Path"/>.</summary>
    public PagingStyle PagingStyle { get; }

    /// <summary>
    /// Gets the paging segment word, for example <c>page</c> in <c>/posts/page/2</c>. Exactly one URL path
    /// segment that needs no escaping in a URL path or an HTML attribute. Used by <see cref="PagingStyle.Path"/>.
    /// </summary>
    public string PagingSegment { get; }

    /// <summary>Initializes a new instance of the <see cref="CollectionDefinition"/> class.</summary>
    /// <param name="name">The collection name.</param>
    /// <param name="folder">The relative content folder; same rules as <see cref="ContentPath"/>.</param>
    /// <param name="urlPattern">The URL pattern.</param>
    /// <param name="sort">The sort order, or <see langword="null"/>.</param>
    /// <param name="defaultSlot">The default slot name.</param>
    /// <param name="listed">The places where the collection is linked; only defined <see cref="ListingPlaces"/> bits.</param>
    /// <param name="pageSize">The page size, from 1 to <see cref="MaxPageSize"/>.</param>
    /// <param name="pagingStyle">The URL form of the follow-up pages.</param>
    /// <param name="pagingSegment">The paging segment word; one URL path segment without characters that need escaping.</param>
    /// <exception cref="ArgumentException">An argument is invalid.</exception>
    public CollectionDefinition(
        string name,
        string folder,
        UrlPattern urlPattern,
        ContentSort? sort,
        string defaultSlot,
        ListingPlaces listed = ListingPlaces.None,
        int pageSize = DefaultPageSize,
        PagingStyle pagingStyle = PagingStyle.Path,
        string pagingSegment = "page"
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultSlot);
        if (!ContentPath.TryCreate(folder, out _))
        {
            throw new ArgumentException($"'{folder}' is not a valid content folder.", nameof(folder));
        }

        if (pageSize is < 1 or > MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageSize),
                pageSize,
                $"Page size must be between 1 and {MaxPageSize}."
            );
        }

        if (!Enum.IsDefined(pagingStyle))
        {
            throw new ArgumentOutOfRangeException(nameof(pagingStyle), pagingStyle, "Unknown paging style.");
        }

        if ((listed & ~(ListingPlaces.Header | ListingPlaces.Footer | ListingPlaces.Sidebar)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(listed), listed, "Unknown listing place.");
        }

        if (!IsValidSegment(pagingSegment))
        {
            throw new ArgumentException($"'{pagingSegment}' is not a valid paging segment.", nameof(pagingSegment));
        }

        Name = name;
        Folder = folder;
        UrlPattern = urlPattern;
        Sort = sort;
        DefaultSlot = defaultSlot;
        Listed = listed;
        PageSize = pageSize;
        PagingStyle = pagingStyle;
        PagingSegment = pagingSegment;
    }

    private static bool IsValidSegment(string? segment) =>
        !string.IsNullOrEmpty(segment)
        && segment is not ("." or "..")
        && !segment.Any(c =>
            char.IsWhiteSpace(c) || char.IsControl(c) || "/\\?#%<>\"'&".Contains(c, StringComparison.Ordinal)
        );
}
