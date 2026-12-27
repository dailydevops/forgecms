namespace NetEvolve.ForgeCMS.Abstractions.Configuration;

using System.Globalization;

/// <summary>The site configuration, typically loaded from <c>forgecms.yaml</c>.</summary>
public sealed record SiteConfiguration
{
    /// <summary>Gets the site title.</summary>
    public string Title { get; }

    /// <summary>Gets the base URL of the site: an absolute <c>http</c> or <c>https</c> URL with a host, without user info, query or fragment; a path is allowed.</summary>
    public Uri BaseUrl { get; }

    /// <summary>Gets the site language as a BCP 47 tag (<c>language[-script][-region]</c>), for example <c>de</c> or <c>en-US</c>.</summary>
    public string Language { get; }

    /// <summary>
    /// Gets the content languages from <c>site.languages</c>, in the order written. Empty when the site has no list
    /// (a site as before: one language, no prefix, nothing about languages is looked at in the content). With a list,
    /// it contains <see cref="Language"/>.
    /// </summary>
    public IReadOnlyList<SiteLanguage> Languages { get; }

    /// <summary>The maximum number of entries of <see cref="Languages"/>.</summary>
    public const int MaxLanguages = 20;

    /// <summary>Gets what a visitor gets for a language without a published translation (<c>site.missingTranslation</c>).</summary>
    public MissingTranslationMode MissingTranslation { get; }

    /// <summary>Gets whether the site serves more than one language: <see cref="Languages"/> has at least two entries. A list with one entry behaves like no list: no prefix exists.</summary>
    public bool IsMultilingual => Languages.Count > 1;

    /// <summary>Finds a configured language by its tag (ordinal, ignoring case).</summary>
    /// <param name="tag">The tag, for example <see cref="Language"/> for the default language.</param>
    /// <returns>The entry of <see cref="Languages"/>, or <see langword="null"/> when there is none (also for every tag when the site has no list).</returns>
    public SiteLanguage? FindLanguage(string tag) =>
        Languages.FirstOrDefault(l => string.Equals(l.Tag, tag, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Gets whether the review step is on (<c>publishing.review</c> in <c>forgecms.yaml</c>, default <see langword="false"/>):
    /// an actor without the right to edit all content cannot publish and submits drafts for review instead.
    /// </summary>
    public bool ReviewRequired { get; }

    /// <summary>Gets the consent banner (<c>consent:</c> in <c>forgecms.yaml</c>), or <see langword="null"/> when the banner is off.</summary>
    public ConsentBannerConfiguration? ConsentBanner { get; }

    /// <summary>Gets the collections; names are unique (ordinal, case-sensitive).</summary>
    public IReadOnlyList<CollectionDefinition> Collections { get; }

    /// <summary>Gets the sections not known to ForgeCMS, preserved as loaded.</summary>
    public IReadOnlyDictionary<string, object?> Sections { get; }

    /// <summary>Initializes a new instance of the <see cref="SiteConfiguration"/> class without a language list (one language).</summary>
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
        : this(title, baseUrl, collections, sections, language, [], MissingTranslationMode.Fallback) { }

    /// <summary>Initializes a new instance of the <see cref="SiteConfiguration"/> class with content languages.</summary>
    /// <param name="title">The site title.</param>
    /// <param name="baseUrl">The base URL.</param>
    /// <param name="collections">The collections.</param>
    /// <param name="sections">Unknown sections to preserve, or <see langword="null"/> for none.</param>
    /// <param name="language">The default language tag.</param>
    /// <param name="languages">The content languages; empty for a site without a list.</param>
    /// <param name="missingTranslation">What a visitor gets for a missing translation.</param>
    /// <param name="reviewRequired">Whether the review step is on.</param>
    /// <param name="consentBanner">The consent banner, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentException">
    /// As for the other constructor, and: <paramref name="languages"/> has more than <see cref="MaxLanguages"/> entries,
    /// two entries have the same <see cref="SiteLanguage.Prefix"/>, a non-empty list does not contain
    /// <paramref name="language"/> (ignoring case), or the first folder segment of a collection equals a language prefix.
    /// </exception>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public SiteConfiguration(
        string title,
        Uri baseUrl,
        IReadOnlyList<CollectionDefinition> collections,
        IReadOnlyDictionary<string, object?>? sections,
        string language,
        IReadOnlyList<SiteLanguage> languages,
        MissingTranslationMode missingTranslation,
        bool reviewRequired = false,
        ConsentBannerConfiguration? consentBanner = null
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
        ArgumentNullException.ThrowIfNull(languages);
        if (!SiteLanguage.IsValidTag(language))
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

        if (!Enum.IsDefined(missingTranslation))
        {
            throw new ArgumentOutOfRangeException(nameof(missingTranslation), missingTranslation, "Unknown mode.");
        }

        if (languages.Count > MaxLanguages)
        {
            throw new ArgumentException($"At most {MaxLanguages} languages are allowed.", nameof(languages));
        }

        var prefixes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in languages)
        {
            if (!prefixes.Add(entry.Prefix))
            {
                throw new ArgumentException($"Duplicate language '{entry.Tag}'.", nameof(languages));
            }
        }

        if (
            languages.Count > 0
            && !languages.Any(l => string.Equals(l.Tag, language, StringComparison.OrdinalIgnoreCase))
        )
        {
            throw new ArgumentException(
                $"The language list does not contain the default language '{language}'.",
                nameof(languages)
            );
        }

        foreach (var collection in collections)
        {
            var first = collection.Folder.Split('/', 2)[0];
            if (prefixes.Contains(CultureInfo.InvariantCulture.TextInfo.ToLower(first)))
            {
                throw new ArgumentException(
                    $"The folder of collection '{collection.Name}' starts with the language prefix '{first}'.",
                    nameof(collections)
                );
            }
        }

        Title = title;
        Language = language;
        Languages = languages;
        MissingTranslation = missingTranslation;
        ReviewRequired = reviewRequired;
        ConsentBanner = consentBanner;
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
