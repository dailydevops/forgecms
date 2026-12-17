namespace NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>The site configuration, typically loaded from <c>forgecms.yaml</c>.</summary>
public sealed record SiteConfiguration
{
    /// <summary>Gets the site title.</summary>
    public string Title { get; }

    /// <summary>Gets the base URL of the site.</summary>
    public Uri BaseUrl { get; }

    /// <summary>Gets the collections; names are unique (ordinal, case-sensitive).</summary>
    public IReadOnlyList<CollectionDefinition> Collections { get; }

    /// <summary>Gets the sections not known to ForgeCMS, preserved as loaded.</summary>
    public IReadOnlyDictionary<string, object?> Sections { get; }

    /// <summary>Initializes a new instance of the <see cref="SiteConfiguration"/> class.</summary>
    /// <param name="title">The site title.</param>
    /// <param name="baseUrl">The base URL.</param>
    /// <param name="collections">The collections.</param>
    /// <param name="sections">Unknown sections to preserve, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentException">The title is empty or a collection name occurs more than once.</exception>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public SiteConfiguration(
        string title,
        Uri baseUrl,
        IReadOnlyList<CollectionDefinition> collections,
        IReadOnlyDictionary<string, object?>? sections = null
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(baseUrl);
        ArgumentNullException.ThrowIfNull(collections);

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var collection in collections)
        {
            if (!names.Add(collection.Name))
            {
                throw new ArgumentException($"Duplicate collection name '{collection.Name}'.", nameof(collections));
            }
        }

        Title = title;
        BaseUrl = baseUrl;
        Collections = collections;
        Sections = sections ?? new Dictionary<string, object?>();
    }
}
