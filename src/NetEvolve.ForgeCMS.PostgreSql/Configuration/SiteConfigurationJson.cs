namespace NetEvolve.ForgeCMS.PostgreSql.Configuration;

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.PostgreSql.Content;

/// <summary>
/// The JSON form of <see cref="SiteConfiguration"/> in the <c>site_settings</c> row. The configuration types have validating
/// constructors and no parameterless one, so they are mapped through the plain records below instead of being (de)serialized
/// directly: no reflection into private state, and the constructors stay the single place of the shared rules. The shape follows
/// <c>forgecms.yaml</c> (camelCase, enums as strings); unknown properties are rejected.
/// </summary>
internal static partial class SiteConfigurationJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize(SiteConfiguration configuration) =>
        JsonSerializer.Serialize(ToDocument(configuration), Options);

    /// <summary>Parses and validates a document with the rules of the YAML loader.</summary>
    /// <exception cref="PostgreSqlSiteConfigurationException">
    /// The document is invalid. The message names the field and neither it nor an inner exception carries a stored value,
    /// because the exception is logged.
    /// </exception>
    public static SiteConfiguration Deserialize(string json, ReservedPrefixSet? reserved)
    {
        try
        {
            var document = JsonSerializer.Deserialize<SiteDocument>(json, Options)
                ?? throw new PostgreSqlSiteConfigurationException("The document must be an object.");
            return FromDocument(document, reserved ?? ReservedPrefixSet.Default);
        }
        catch (JsonException ex)
        {
            // The path can hold unknown property names and map keys, which are stored values too.
            throw new PostgreSqlSiteConfigurationException(
                $"The document is not valid JSON of the expected shape at '{KnownPath().Match(ex.Path ?? "$").Value}'."
            );
        }
        catch (ArgumentException ex)
        {
            throw new PostgreSqlSiteConfigurationException($"The value of '{ex.ParamName}' is not valid.");
        }
    }

    // The leading part of a JSON path that consists of indexes and the property names of the records below.
    [GeneratedRegex(
        @"^\$(\[\d+\]|\.(title|baseUrl|language|languages|code|name|missingTranslation|reviewRequired|consent|text|acceptLabel|declineLabel|settingsLabel|version|months|translations|collections|folder|urlPattern|sort|field|direction|defaultSlot|listed|pageSize|paging|pagingSegment|sections)(?!\w))*",
        RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex KnownPath();

    private static SiteDocument ToDocument(SiteConfiguration c) =>
        new()
        {
            Title = c.Title,
            BaseUrl = c.BaseUrl.OriginalString,
            Language = c.Language,
            Languages =
                c.Languages.Count == 0 ? null : [.. c.Languages.Select(l => new LanguageDocument(l.Tag, l.Name))],
            MissingTranslation = c.Languages.Count < 2 ? null : c.MissingTranslation,
            ReviewRequired = c.ReviewRequired,
            Consent = c.ConsentBanner is null ? null : ToDocument(c.ConsentBanner),
            Collections = [.. c.Collections.Select(ToDocument)],
            Sections = c.Sections.ToDictionary(p => p.Key, p => p.Value),
        };

    private static CollectionDocument ToDocument(CollectionDefinition c) =>
        new()
        {
            Name = c.Name,
            Folder = c.Folder,
            UrlPattern = c.UrlPattern.Value,
            Sort = c.Sort,
            DefaultSlot = c.DefaultSlot,
            Listed = c.Listed,
            PageSize = c.PageSize,
            Paging = c.PagingStyle,
            PagingSegment = c.PagingStyle == PagingStyle.Query ? null : c.PagingSegment,
        };

    private static ConsentDocument ToDocument(ConsentBannerConfiguration c) =>
        new()
        {
            Title = c.Title,
            Text = c.Text,
            AcceptLabel = c.AcceptLabel,
            DeclineLabel = c.DeclineLabel,
            SettingsLabel = c.SettingsLabel,
            Version = c.TextVersion,
            Months = c.ValidityMonths,
            Translations =
                c.Translations.Count == 0 ? null : c.Translations.ToDictionary(p => p.Key, p => ToDocument(p.Value)),
        };

    private static SiteConfiguration FromDocument(SiteDocument d, ReservedPrefixSet reserved)
    {
        var language = d.Language ?? "en";
        var languages = (d.Languages ?? []).Select(Entry).Select(l => new SiteLanguage(l.Code, l.Name)).ToList();
        if (d.Languages is { Count: 0 })
        {
            throw new PostgreSqlSiteConfigurationException(SiteConfigurationRules.EmptyLanguageList);
        }

        // The rules the YAML loader applies on top of the constructors of the configuration types.
        if (d.MissingTranslation is not null && languages.Count < 2)
        {
            throw new PostgreSqlSiteConfigurationException(SiteConfigurationRules.MissingTranslationWithoutLanguages);
        }

        if (SiteConfigurationRules.ReservedLanguagePrefix(languages, language, reserved) is { } clash)
        {
            throw new PostgreSqlSiteConfigurationException(
                $"The prefix of 'languages[{clash.Index}]' is a reserved path prefix of the host."
            );
        }

        var folders = new HashSet<string>(StringComparer.Ordinal);
        var collections = new List<CollectionDefinition>();
        foreach (var c in d.Collections ?? [])
        {
            var collection = FromDocument(Entry(c));
            if (!folders.Add(collection.Folder))
            {
                throw new PostgreSqlSiteConfigurationException(
                    $"Duplicate collection folder in 'collections[{collections.Count}].folder'."
                );
            }

            collections.Add(collection);
        }

        var sections = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in d.Sections ?? [])
        {
            sections[key] = value is JsonElement element ? PostgreSqlContentStore.ToObject(element) : value;
        }

        return new SiteConfiguration(
            d.Title ?? throw new PostgreSqlSiteConfigurationException("The required property 'title' is missing."),
            Uri.TryCreate(d.BaseUrl, UriKind.Absolute, out var baseUrl)
                ? baseUrl
                : throw new PostgreSqlSiteConfigurationException("The value of 'baseUrl' is not an absolute URL."),
            collections,
            sections,
            language,
            languages,
            d.MissingTranslation ?? MissingTranslationMode.Fallback,
            d.ReviewRequired,
            d.Consent is null ? null : FromDocument(d.Consent)
        );
    }

    // The serializer enforces no nullability inside lists and maps: a hand-edited row can hold null there.
    private static T Entry<T>(T? entry)
        where T : class =>
        entry ?? throw new PostgreSqlSiteConfigurationException("A list or map entry must not be null.");

    private static CollectionDefinition FromDocument(CollectionDocument c) =>
        c is { Paging: PagingStyle.Query, PagingSegment: not null }
            ? throw new PostgreSqlSiteConfigurationException(SiteConfigurationRules.PagingSegmentWithQuery)
            : new(
                c.Name ?? throw new PostgreSqlSiteConfigurationException("A collection needs a 'name'."),
                c.Folder ?? throw new PostgreSqlSiteConfigurationException("A collection needs a 'folder'."),
                UrlPattern.TryCreate(c.UrlPattern, out var pattern)
                    ? pattern
                    : throw new PostgreSqlSiteConfigurationException(
                        "The value of 'urlPattern' is not a valid URL pattern."
                    ),
                c.Sort,
                c.DefaultSlot ?? throw new PostgreSqlSiteConfigurationException("A collection needs a 'defaultSlot'."),
                c.Listed,
                c.PageSize ?? CollectionDefinition.DefaultPageSize,
                c.Paging,
                c.PagingSegment ?? "page"
            );

    private static ConsentBannerConfiguration FromDocument(ConsentDocument c) =>
        new(
            c.Title!,
            c.Text!,
            c.AcceptLabel!,
            c.DeclineLabel!,
            c.SettingsLabel!,
            c.Version ?? "1",
            c.Months ?? ConsentBannerConfiguration.DefaultValidityMonths
        )
        {
            Translations = (c.Translations ?? []).ToDictionary(p => p.Key, p => FromDocument(Entry(p.Value))),
        };

    private sealed record SiteDocument
    {
        public string? Title { get; init; }
        public string? BaseUrl { get; init; }
        public string? Language { get; init; }
        public List<LanguageDocument>? Languages { get; init; }
        public MissingTranslationMode? MissingTranslation { get; init; }
        public bool ReviewRequired { get; init; }
        public ConsentDocument? Consent { get; init; }
        public List<CollectionDocument>? Collections { get; init; }
        public Dictionary<string, object?>? Sections { get; init; }
    }

    private sealed record LanguageDocument(string Code, string? Name = null);

    private sealed record CollectionDocument
    {
        public string? Name { get; init; }
        public string? Folder { get; init; }
        public string? UrlPattern { get; init; }
        public ContentSort? Sort { get; init; }
        public string? DefaultSlot { get; init; }
        public ListingPlaces Listed { get; init; }
        public int? PageSize { get; init; }
        public PagingStyle Paging { get; init; }
        public string? PagingSegment { get; init; }
    }

    private sealed record ConsentDocument
    {
        public string? Title { get; init; }
        public string? Text { get; init; }
        public string? AcceptLabel { get; init; }
        public string? DeclineLabel { get; init; }
        public string? SettingsLabel { get; init; }
        public string? Version { get; init; }
        public int? Months { get; init; }
        public Dictionary<string, ConsentDocument>? Translations { get; init; }
    }
}
