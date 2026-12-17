namespace NetEvolve.ForgeCMS.Abstractions.Configuration;

using System.Text.RegularExpressions;

/// <summary>The site configuration, typically loaded from <c>forgecms.yaml</c>.</summary>
public sealed partial record SiteConfiguration
{
    // Strict language[-script][-region] instead of CultureInfo: CultureInfo accepts arbitrary text on Linux (ICU),
    // while the value ends up in <html lang>.
    [GeneratedRegex("^[A-Za-z]{2,3}(-[A-Za-z]{4})?(-([A-Za-z]{2}|[0-9]{3}))?\\z", RegexOptions.CultureInvariant)]
    private static partial Regex LanguageTag();

    /// <summary>Gets the site title.</summary>
    public string Title { get; }

    /// <summary>Gets the base URL of the site: an absolute <c>http</c> or <c>https</c> URL with a host, without user info, query or fragment; a path is allowed.</summary>
    public Uri BaseUrl { get; }

    /// <summary>Gets the site language as a BCP 47 tag (<c>language[-script][-region]</c>), for example <c>de</c> or <c>en-US</c>.</summary>
    public string Language { get; }

    /// <summary>Gets the collections; names are unique (ordinal, case-sensitive).</summary>
    public IReadOnlyList<CollectionDefinition> Collections { get; }

    /// <summary>Gets the sections not known to ForgeCMS, preserved as loaded.</summary>
    public IReadOnlyDictionary<string, object?> Sections { get; }

    /// <summary>Initializes a new instance of the <see cref="SiteConfiguration"/> class.</summary>
    /// <param name="title">The site title.</param>
    /// <param name="baseUrl">The base URL.</param>
    /// <param name="collections">The collections.</param>
    /// <param name="sections">Unknown sections to preserve, or <see langword="null"/> for none.</param>
    /// <param name="language">The language tag; defaults to <c>en</c>.</param>
    /// <exception cref="ArgumentException">The title is empty, the base URL is not an absolute http(s) URL with a host and without user info, query, fragment or control characters, the language is not a valid tag, or a collection name occurs more than once.</exception>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public SiteConfiguration(
        string title,
        Uri baseUrl,
        IReadOnlyList<CollectionDefinition> collections,
        IReadOnlyDictionary<string, object?>? sections = null,
        string language = "en"
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(baseUrl);
        ArgumentNullException.ThrowIfNull(collections);
        if (!IsValidBaseUrl(baseUrl))
        {
            throw new ArgumentException(
                "The base URL must be an absolute http or https URL with a host, without user info, query or fragment.",
                nameof(baseUrl)
            );
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        if (!LanguageTag().IsMatch(language))
        {
            throw new ArgumentException($"'{language}' is not a valid language tag.", nameof(language));
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var collection in collections)
        {
            if (!names.Add(collection.Name))
            {
                throw new ArgumentException($"Duplicate collection name '{collection.Name}'.", nameof(collections));
            }
        }

        Title = title;
        Language = language;
        BaseUrl = baseUrl;
        Collections = collections;
        Sections = sections ?? new Dictionary<string, object?>();
    }

    // Uri.TryCreate(Absolute) alone also yields file:///x on Linux for "/x"; check scheme and parts explicitly.
    private static bool IsValidBaseUrl(Uri uri) =>
        uri.IsAbsoluteUri
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && uri.Host.Length > 0
        && uri.UserInfo.Length == 0
        && uri.Query.Length == 0
        && uri.Fragment.Length == 0
        && !uri.OriginalString.Any(char.IsControl);
}
