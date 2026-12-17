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

    /// <summary>Gets a value indicating whether the collection is listed.</summary>
    public bool Listed { get; }

    /// <summary>Gets the page size, or <see langword="null"/> when unpaged. Otherwise greater than zero.</summary>
    public int? PageSize { get; }

    /// <summary>Initializes a new instance of the <see cref="CollectionDefinition"/> class.</summary>
    /// <param name="name">The collection name.</param>
    /// <param name="folder">The relative content folder; same rules as <see cref="ContentPath"/>.</param>
    /// <param name="urlPattern">The URL pattern.</param>
    /// <param name="sort">The sort order, or <see langword="null"/>.</param>
    /// <param name="defaultSlot">The default slot name.</param>
    /// <param name="listed">Whether the collection is listed.</param>
    /// <param name="pageSize">The page size, or <see langword="null"/> for no paging.</param>
    /// <exception cref="ArgumentException">An argument is invalid.</exception>
    public CollectionDefinition(
        string name,
        string folder,
        UrlPattern urlPattern,
        ContentSort? sort,
        string defaultSlot,
        bool listed = false,
        int? pageSize = null
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultSlot);
        if (!ContentPath.TryCreate(folder, out _))
        {
            throw new ArgumentException($"'{folder}' is not a valid content folder.", nameof(folder));
        }

        if (pageSize is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), pageSize, "Page size must be greater than zero.");
        }

        Name = name;
        Folder = folder;
        UrlPattern = urlPattern;
        Sort = sort;
        DefaultSlot = defaultSlot;
        Listed = listed;
        PageSize = pageSize;
    }
}
