namespace NetEvolve.ForgeCMS.FlatFile.Configuration;

using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

/// <summary>Loads and validates <c>forgecms.yaml</c> from the content root and keeps the last valid configuration.</summary>
public sealed partial class SiteConfigurationLoader : ISiteConfigurationProvider
{
    private static readonly string[] SiteKeys = ["title", "baseUrl", "language", "languages", "missingTranslation"];
    private static readonly string[] PublishingKeys = ["review"];
    private static readonly string[] ConsentKeys =
    [
        "title",
        "text",
        "acceptLabel",
        "declineLabel",
        "settingsLabel",
        "titleKey",
        "textKey",
        "acceptLabelKey",
        "declineLabelKey",
        "settingsLabelKey",
        "version",
        "months",
    ];
    private static readonly string[] ConsentTextFields =
    [
        "title",
        "text",
        "acceptLabel",
        "declineLabel",
        "settingsLabel",
    ];
    private static readonly string[] LanguageKeys = ["code", "name"];
    private static readonly string[] CollectionKeys =
    [
        "name",
        "folder",
        "urlPattern",
        "sort",
        "defaultSlot",
        "listed",
        "pageSize",
        "paging",
        "pagingSegment",
    ];

    private readonly string _filePath;
    private readonly ILogger<SiteConfigurationLoader> _logger;
    private readonly ReservedPrefixSet? _reserved;
    private SiteConfiguration? _current;
    private (string Before, string After)? _ownWrite;

    /// <summary>Initializes a new instance of the <see cref="SiteConfigurationLoader"/> class.</summary>
    /// <param name="contentRoot">The content root that contains <c>forgecms.yaml</c>.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="reserved">
    /// The reserved prefixes the core registers, against which the prefixes of the languages are checked; <see langword="null"/> means only the fixed ones.
    /// </param>
    public SiteConfigurationLoader(
        string contentRoot,
        ILogger<SiteConfigurationLoader> logger,
        ReservedPrefixSet? reserved = null
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentRoot);
        ArgumentNullException.ThrowIfNull(logger);
        _filePath = Path.Combine(contentRoot, "forgecms.yaml");
        _logger = logger;
        _reserved = reserved;
    }

    /// <summary>Gets the last valid configuration.</summary>
    /// <exception cref="InvalidOperationException">No configuration was loaded yet.</exception>
    public SiteConfiguration Current =>
        Volatile.Read(ref _current)
        ?? throw new InvalidOperationException("The site configuration has not been loaded.");

    /// <summary>Loads the file. Use at startup.</summary>
    /// <exception cref="SiteConfigurationException">The file is missing or invalid.</exception>
    public void Load() => Volatile.Write(ref _current, Parse());

    /// <summary>Reloads the file. An invalid file is logged and the last valid configuration stays.</summary>
    /// <returns><see langword="true"/> when the new configuration was applied.</returns>
    public bool Reload()
    {
        try
        {
            Volatile.Write(ref _current, Parse());
            return true;
        }
        catch (SiteConfigurationException ex)
        {
            LogInvalid(_logger, ex.Message, ex);
            return false;
        }
    }

    // The gate of the settings store, which owns it. The file watcher takes it too, so it never sees a write without the
    // announcement of that write. Without a store there is no own write and no gate.
    internal SemaphoreSlim? WriteGate { get; set; }

    // The settings store announces its writes of the file as content hashes. The file watcher takes the announcement with
    // the next change it sees and does not report that change again. Both members are called while WriteGate is held.
    internal void ExpectOwnWrite(byte[] before, byte[] after)
    {
        var (from, to) = (FileHash(before), FileHash(after));
        // Several writes the watcher has not seen yet count as one.
        _ownWrite = (_ownWrite is { } pending && pending.After == from ? pending.Before : from, to);
    }

    internal (string Before, string After)? TakeOwnWrite()
    {
        var result = _ownWrite;
        _ownWrite = null;
        return result;
    }

    internal static string FileHash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Invalid site configuration, keeping the last valid one: {Reason}"
    )]
    private static partial void LogInvalid(ILogger logger, string reason, Exception exception);

    private SiteConfiguration Parse()
    {
        string text;
        try
        {
            text = File.ReadAllText(_filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SiteConfigurationException(_filePath, 0, 0, "The file cannot be read.", ex);
        }

        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(text));
        }
        catch (YamlException ex)
        {
            throw new SiteConfigurationException(_filePath, (int)ex.Start.Line, (int)ex.Start.Column, ex.Message, ex);
        }

        if (stream.Documents.Count == 0 || stream.Documents[0].RootNode is not YamlMappingNode root)
        {
            throw Fail(
                stream.Documents.Count == 0 ? null : stream.Documents[0].RootNode,
                "The root must be a mapping."
            );
        }

        YamlMappingNode? site = null;
        YamlSequenceNode? collections = null;
        var sections = new Dictionary<string, object?>(StringComparer.Ordinal);
        var reviewRequired = false;
        ConsentBannerConfiguration? consentBanner = null;
        ConsentReferences? consentReferences = null;
        foreach (var (key, value) in root.Children)
        {
            switch (Key(key))
            {
                case "site":
                    site = value as YamlMappingNode ?? throw Fail(value, "'site' must be a mapping.");
                    break;
                case "collections":
                    collections = value as YamlSequenceNode ?? throw Fail(value, "'collections' must be a list.");
                    break;
                case "publishing":
                    reviewRequired = ParsePublishing(value);
                    break;
                case "consent":
                    consentBanner = ParseConsent(value, out consentReferences);
                    break;
                default:
                    sections[Key(key)] = ToObject(value);
                    break;
            }
        }

        if (site is null)
        {
            throw Fail(root, "The required section 'site' is missing.");
        }

        var siteValues = Values(site, SiteKeys);
        var (title, titleNode) = Required(site, siteValues, "title");
        if (string.IsNullOrWhiteSpace(title))
        {
            throw Fail(titleNode, "'title' must not be empty.");
        }

        var (baseUrlText, baseUrlNode) = Required(site, siteValues, "baseUrl");
        if (!Uri.TryCreate(baseUrlText, UriKind.Absolute, out var baseUrl))
        {
            throw Fail(baseUrlNode, $"'{baseUrlText}' is not an absolute URL.");
        }

        try
        {
            _ = new SiteConfiguration(title, baseUrl, []);
        }
        catch (ArgumentException ex)
        {
            throw Fail(baseUrlNode, $"'{baseUrlText}' is not valid: {ex.Message}", ex);
        }

        var language = "en";
        if (siteValues.TryGetValue("language", out var languageEntry))
        {
            language = Scalar(languageEntry);
            try
            {
                _ = new SiteConfiguration(title, baseUrl, [], null, language);
            }
            catch (ArgumentException ex)
            {
                throw Fail(languageEntry.Value, $"'{language}' is not a valid language tag.", ex);
            }
        }

        var languages = ParseLanguages(siteValues, language);
        var missingTranslation = ParseMissingTranslation(siteValues, languages);
        if (consentReferences is not null)
        {
            consentBanner = ResolveConsent(consentReferences, language, languages);
        }

        var definitions = new List<CollectionDefinition>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var folders = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in collections?.Children ?? [])
        {
            var definition = ParseCollection(node);
            if (!names.Add(definition.Name))
            {
                throw Fail(node, $"Duplicate collection name '{definition.Name}'.");
            }

            if (!folders.Add(definition.Folder))
            {
                throw Fail(node, SiteConfigurationRules.DuplicateFolder(definition.Folder));
            }

            var first = definition.Folder.Split('/', 2)[0];
            if (languages.Any(l => string.Equals(l.Prefix, first, StringComparison.OrdinalIgnoreCase)))
            {
                throw Fail(
                    node,
                    $"The folder '{definition.Folder}' of collection '{definition.Name}' starts with the language prefix '{first}'; a language folder would be ambiguous."
                );
            }

            definitions.Add(definition);
        }

        return new SiteConfiguration(
            title,
            baseUrl,
            definitions,
            sections,
            language,
            languages,
            missingTranslation,
            reviewRequired,
            consentBanner
        );
    }

    // The texts are either written in the section (one language) or named by keys that the text files per language resolve.
    // In the second case this returns null and the references; ResolveConsent finishes once the languages are known.
    private ConsentBannerConfiguration? ParseConsent(YamlNode node, out ConsentReferences? references)
    {
        references = null;
        if (node is not YamlMappingNode map)
        {
            throw Fail(node, "'consent' must be a mapping.");
        }

        var values = Values(map, ConsentKeys);
        string Text(string key) => Required(map, values, key).Value;
        var hasKeys = ConsentTextFields.Any(f => values.ContainsKey(f + "Key"));
        if (hasKeys && ConsentTextFields.Any(values.ContainsKey))
        {
            throw Fail(
                map,
                "'consent' takes either the texts (title, text, acceptLabel, declineLabel, settingsLabel) or the keys (titleKey, textKey, acceptLabelKey, declineLabelKey, settingsLabelKey), not both."
            );
        }

        var months = ConsentBannerConfiguration.DefaultValidityMonths;
        if (values.TryGetValue("months", out var monthsEntry))
        {
            // Only a plain whole number: not a quoted text, not 6.5.
            months =
                monthsEntry.Value is YamlScalarNode { Style: ScalarStyle.Plain, Value: { } digits }
                && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : throw Fail(monthsEntry.Value, "'consent.months' must be a whole number from 1 to 12.");
        }

        var versionEntry = values.TryGetValue("version", out var found) ? found : default;
        var version = values.ContainsKey("version") ? Scalar(versionEntry) : "1";
        if (hasKeys)
        {
            references = new ConsentReferences(
                ConsentTextFields.ToDictionary(f => f, f => Required(map, values, f + "Key").Value),
                version,
                months,
                map,
                values.TryGetValue("version", out var v) ? v.Value : map,
                values.TryGetValue("months", out var m) ? m.Value : map
            );
            return null;
        }

        try
        {
            return new ConsentBannerConfiguration(
                Text("title"),
                Text("text"),
                Text("acceptLabel"),
                Text("declineLabel"),
                Text("settingsLabel"),
                version,
                months
            );
        }
        catch (ArgumentException ex)
        {
            var key = ex.ParamName switch
            {
                "textVersion" => "version",
                "validityMonths" => "months",
                var name => name,
            };
            throw Fail(
                key is not null && values.TryGetValue(key, out var entry) ? entry.Value : map,
                $"'consent.{key}' is not valid: {ex.Message.Split(" (Parameter", 2)[0]}",
                ex
            );
        }
    }

    private sealed record ConsentReferences(
        Dictionary<string, string> Keys,
        string Version,
        int Months,
        YamlNode Section,
        YamlNode VersionNode,
        YamlNode MonthsEntry
    );

    private sealed record TextFile(string Path, YamlMappingNode Root, Dictionary<string, YamlScalarNode> Values);

    // The banner of the default language, with the banner of every site language as a translation. A language without file or
    // key takes the text of the default language; the default language itself must have every key.
    private ConsentBannerConfiguration ResolveConsent(
        ConsentReferences references,
        string defaultLanguage,
        List<SiteLanguage> languages
    )
    {
        var fallback = LoadTexts(defaultLanguage)
            ?? throw new SiteConfigurationException(
                TextsPath(defaultLanguage),
                0,
                0,
                $"The text file of the default language '{defaultLanguage}' is missing (required by 'consent')."
            );
        foreach (var field in ConsentTextFields)
        {
            if (!fallback.Values.ContainsKey(references.Keys[field]))
            {
                throw FailIn(
                    fallback.Path,
                    fallback.Root,
                    $"The key '{references.Keys[field]}' of 'consent.{field}Key' is missing."
                );
            }
        }

        ConsentBannerConfiguration Build(TextFile own)
        {
            var picked = ConsentTextFields
                .Select(f =>
                    own.Values.TryGetValue(references.Keys[f], out var node)
                        ? (File: own, Node: node)
                        : (File: fallback, Node: fallback.Values[references.Keys[f]])
                )
                .ToArray();
            try
            {
                return new ConsentBannerConfiguration(
                    picked[0].Node.Value ?? string.Empty,
                    picked[1].Node.Value ?? string.Empty,
                    picked[2].Node.Value ?? string.Empty,
                    picked[3].Node.Value ?? string.Empty,
                    picked[4].Node.Value ?? string.Empty,
                    references.Version,
                    references.Months
                );
            }
            catch (ArgumentOutOfRangeException ex)
            {
                throw Fail(
                    references.MonthsEntry,
                    $"'consent.months' is not valid: {ex.Message.Split(" (Parameter", 2)[0]}",
                    ex
                );
            }
            catch (ArgumentException ex)
            {
                var index = Array.IndexOf(ConsentTextFields, ex.ParamName);
                if (index < 0)
                {
                    throw Fail(
                        references.VersionNode,
                        $"'consent.version' is not valid: {ex.Message.Split(" (Parameter", 2)[0]}",
                        ex
                    );
                }

                throw FailIn(
                    picked[index].File.Path,
                    picked[index].Node,
                    $"The text '{references.Keys[ConsentTextFields[index]]}' is not valid: {ex.Message.Split(" (Parameter", 2)[0]}",
                    ex
                );
            }
        }

        var translations = new Dictionary<string, ConsentBannerConfiguration>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in languages.Count == 0 ? [defaultLanguage] : languages.Select(l => l.Tag))
        {
            translations[tag] = Build(
                string.Equals(tag, defaultLanguage, StringComparison.OrdinalIgnoreCase)
                    ? fallback
                    : LoadTexts(tag) ?? fallback
            );
        }

        return translations[defaultLanguage] with
        {
            Translations = translations,
        };
    }

    private string TextsPath(string tag) =>
        Path.Combine(Path.GetDirectoryName(_filePath)!, "texts", $"consent.{tag}.yaml");

    // The text file of a language: a mapping of key to text. Null when the file does not exist.
    private TextFile? LoadTexts(string tag)
    {
        var path = TextsPath(tag);
        string text;
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SiteConfigurationException(path, 0, 0, "The file cannot be read.", ex);
        }

        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(text));
        }
        catch (YamlException ex)
        {
            throw new SiteConfigurationException(path, (int)ex.Start.Line, (int)ex.Start.Column, ex.Message, ex);
        }

        if (stream.Documents.Count == 0 || stream.Documents[0].RootNode is not YamlMappingNode root)
        {
            throw FailIn(
                path,
                stream.Documents.Count == 0 ? null : stream.Documents[0].RootNode,
                "The root must be a mapping of key to text."
            );
        }

        var values = new Dictionary<string, YamlScalarNode>(StringComparer.Ordinal);
        foreach (var (key, value) in root.Children)
        {
            if (value is not YamlScalarNode scalar)
            {
                throw FailIn(path, value, $"'{Key(key)}' must be a scalar value.");
            }

            if (!values.TryAdd(Key(key), scalar))
            {
                throw FailIn(path, key, $"Duplicate key '{Key(key)}'.");
            }
        }

        return new TextFile(path, root, values);
    }

    private bool ParsePublishing(YamlNode node)
    {
        if (node is not YamlMappingNode map)
        {
            throw Fail(node, "'publishing' must be a mapping.");
        }

        var values = Values(map, PublishingKeys);
        if (!values.TryGetValue("review", out var entry))
        {
            return false;
        }

        // Only the two YAML booleans of the file are accepted, not 'yes', '1' or a quoted text.
        return entry.Value switch
        {
            YamlScalarNode { Style: ScalarStyle.Plain, Value: "true" } => true,
            YamlScalarNode { Style: ScalarStyle.Plain, Value: "false" } => false,
            _ => throw Fail(entry.Value, "'publishing.review' must be true or false."),
        };
    }

    private List<SiteLanguage> ParseLanguages(
        Dictionary<string, KeyValuePair<YamlNode, YamlNode>> siteValues,
        string defaultLanguage
    )
    {
        var result = new List<SiteLanguage>();
        if (!siteValues.TryGetValue("languages", out var entry))
        {
            return result;
        }

        if (entry.Value is not YamlSequenceNode list)
        {
            throw Fail(entry.Value, "'languages' must be a list of language tags or of '{ code, name }' entries.");
        }

        if (list.Children.Count == 0)
        {
            throw Fail(list, SiteConfigurationRules.EmptyLanguageList);
        }

        if (list.Children.Count > SiteConfiguration.MaxLanguages)
        {
            throw Fail(list, $"'languages' has more than {SiteConfiguration.MaxLanguages} entries.");
        }

        var prefixes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in list.Children)
        {
            var language = ParseLanguage(node);
            if (!prefixes.Add(language.Prefix))
            {
                throw Fail(node, $"The language '{language.Tag}' is listed twice (tags are compared ignoring case).");
            }

            result.Add(language);
        }

        if (!result.Any(l => string.Equals(l.Tag, defaultLanguage, StringComparison.OrdinalIgnoreCase)))
        {
            throw Fail(
                list,
                $"'languages' does not contain the default language '{defaultLanguage}'; set 'site.language' to one of the listed languages."
            );
        }

        if (SiteConfigurationRules.ReservedLanguagePrefix(result, defaultLanguage, _reserved) is { } clash)
        {
            throw Fail(list.Children[clash.Index], clash.Reason);
        }

        return result;
    }

    private SiteLanguage ParseLanguage(YamlNode node)
    {
        string? name = null;
        var codeNode = node;
        var nameNode = node;
        string code;
        switch (node)
        {
            case YamlScalarNode { Value: { } text }:
                code = text;
                break;
            case YamlMappingNode map:
                var values = Values(map, LanguageKeys);
                (code, codeNode) = Required(map, values, "code");
                if (values.TryGetValue("name", out var nameEntry))
                {
                    name = Scalar(nameEntry);
                    nameNode = nameEntry.Value;
                }

                break;
            default:
                throw Fail(node, "A language must be a tag such as 'de' or a mapping with 'code' and 'name'.");
        }

        if (!SiteLanguage.IsValidTag(code))
        {
            throw Fail(codeNode, $"'{code}' is not a valid language tag (for example 'de' or 'en-US').");
        }

        try
        {
            return new SiteLanguage(code, name);
        }
        catch (ArgumentException ex)
        {
            throw Fail(nameNode, $"The name of the language '{code}' is not valid: {ex.Message}", ex);
        }
    }

    private MissingTranslationMode ParseMissingTranslation(
        Dictionary<string, KeyValuePair<YamlNode, YamlNode>> siteValues,
        List<SiteLanguage> languages
    )
    {
        if (!siteValues.TryGetValue("missingTranslation", out var entry))
        {
            return MissingTranslationMode.Fallback;
        }

        var mode = Scalar(entry).ToUpperInvariant() switch
        {
            "FALLBACK" => MissingTranslationMode.Fallback,
            "NOTFOUND" => MissingTranslationMode.NotFound,
            _ => throw Fail(entry.Value, "'missingTranslation' must be 'fallback' or 'notFound'."),
        };
        return languages.Count < 2
            ? throw Fail(entry.Key, SiteConfigurationRules.MissingTranslationWithoutLanguages)
            : mode;
    }

    private CollectionDefinition ParseCollection(YamlNode node)
    {
        if (node is not YamlMappingNode map)
        {
            throw Fail(node, "A collection must be a mapping.");
        }

        var values = Values(map, CollectionKeys);
        var (name, _) = Required(map, values, "name");
        var (folder, _) = Required(map, values, "folder");
        var (pattern, patternNode) = Required(map, values, "urlPattern");
        var (slot, _) = Required(map, values, "defaultSlot");
        ContentSort? sort = null;
        if (values.TryGetValue("sort", out var sortNode))
        {
            sort = ParseSort(sortNode);
        }

        var listed = ListingPlaces.None;
        if (values.TryGetValue("listed", out var listedEntry))
        {
            listed = ParseListed(listedEntry.Value);
        }

        var pageSize = CollectionDefinition.DefaultPageSize;
        if (values.TryGetValue("pageSize", out var sizeNode))
        {
            pageSize =
                int.TryParse(Scalar(sizeNode), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
                && n is >= 1 and <= CollectionDefinition.MaxPageSize
                    ? n
                    : throw Fail(
                        sizeNode.Value,
                        $"'pageSize' must be an integer from 1 to {CollectionDefinition.MaxPageSize}."
                    );
        }

        var pagingStyle = PagingStyle.Path;
        if (values.TryGetValue("paging", out var pagingNode))
        {
            pagingStyle = Scalar(pagingNode).ToUpperInvariant() switch
            {
                "PATH" => PagingStyle.Path,
                "QUERY" => PagingStyle.Query,
                _ => throw Fail(pagingNode.Value, "'paging' must be 'path' or 'query'."),
            };
        }

        var pagingSegment = "page";
        if (values.TryGetValue("pagingSegment", out var segmentNode))
        {
            if (pagingStyle == PagingStyle.Query)
            {
                throw Fail(segmentNode.Key, SiteConfigurationRules.PagingSegmentWithQuery);
            }

            pagingSegment = Scalar(segmentNode);
        }

        if (!UrlPattern.TryCreate(pattern, out var urlPattern))
        {
            throw Fail(patternNode, $"'{pattern}' is not a valid URL pattern.");
        }

        try
        {
            return new CollectionDefinition(
                name,
                folder,
                urlPattern,
                sort,
                slot,
                listed,
                pageSize,
                pagingStyle,
                pagingSegment
            );
        }
        catch (ArgumentException ex)
        {
            throw Fail(node, ex.Message, ex);
        }
    }

    private ListingPlaces ParseListed(YamlNode node)
    {
        const string Hint = "'listed' must be 'none', 'header', 'footer', 'sidebar' or a list of them.";
        IEnumerable<YamlNode> entries;
        switch (node)
        {
            case YamlScalarNode:
                entries = [node];
                break;
            case YamlSequenceNode { Children.Count: > 0 } sequence:
                entries = sequence.Children;
                break;
            case YamlSequenceNode:
                throw Fail(node, "'listed' must not be an empty list. " + Hint);
            default:
                throw Fail(node, Hint);
        }

        var places = ListingPlaces.None;
        var none = false;
        foreach (var entry in entries)
        {
            if (entry is not YamlScalarNode { Value: { } text })
            {
                throw Fail(entry, "Every entry of 'listed' must be a scalar value. " + Hint);
            }

            switch (text.ToUpperInvariant())
            {
                case "NONE":
                    none = true;
                    break;
                case "HEADER":
                    places |= ListingPlaces.Header;
                    break;
                case "FOOTER":
                    places |= ListingPlaces.Footer;
                    break;
                case "SIDEBAR":
                    places |= ListingPlaces.Sidebar;
                    break;
                case "TRUE" or "FALSE":
                    throw Fail(
                        entry,
                        $"'listed: {text}' is no longer supported; use 'none', 'header', 'footer', 'sidebar' or a list of them."
                    );
                default:
                    throw Fail(entry, $"'{text}' is not a valid listing place. " + Hint);
            }
        }

        return none && places != ListingPlaces.None
            ? throw Fail(node, "'none' cannot be combined with other values in 'listed'.")
            : places;
    }

    private ContentSort ParseSort(KeyValuePair<YamlNode, YamlNode> entry)
    {
        var parts = Scalar(entry).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var direction = SortDirection.Ascending;
        if (
            parts.Length is 0 or > 2
            || !Enum.TryParse<ContentSortField>(parts[0], true, out var field)
            || !Enum.IsDefined(field)
            || (parts.Length == 2 && !TryDirection(parts[1], out direction))
        )
        {
            throw Fail(entry.Value, "'sort' must be '<order|date|title> [asc|desc]'.");
        }

        return new ContentSort(field, direction);
    }

    private static bool TryDirection(string text, out SortDirection direction)
    {
        direction = text.Equals("desc", StringComparison.OrdinalIgnoreCase)
            ? SortDirection.Descending
            : SortDirection.Ascending;
        return text.Equals("asc", StringComparison.OrdinalIgnoreCase)
            || text.Equals("desc", StringComparison.OrdinalIgnoreCase);
    }

    private Dictionary<string, KeyValuePair<YamlNode, YamlNode>> Values(YamlMappingNode map, string[] known)
    {
        var values = new Dictionary<string, KeyValuePair<YamlNode, YamlNode>>(StringComparer.Ordinal);
        foreach (var entry in map.Children)
        {
            var key = Key(entry.Key);
            if (Array.IndexOf(known, key) < 0)
            {
                throw Fail(entry.Key, $"Unknown key '{key}'.");
            }

            if (!values.TryAdd(key, entry))
            {
                throw Fail(entry.Key, $"Duplicate key '{key}'.");
            }
        }

        return values;
    }

    private (string Value, YamlNode Node) Required(
        YamlMappingNode map,
        Dictionary<string, KeyValuePair<YamlNode, YamlNode>> values,
        string key
    ) =>
        values.TryGetValue(key, out var entry)
            ? (Scalar(entry), entry.Value)
            : throw Fail(map, $"The required key '{key}' is missing.");

    private string Scalar(KeyValuePair<YamlNode, YamlNode> entry) =>
        entry.Value is YamlScalarNode { Value: { } v }
            ? v
            : throw Fail(entry.Value, $"'{Key(entry.Key)}' must be a scalar value.");

    private static string Key(YamlNode node) => (node as YamlScalarNode)?.Value ?? string.Empty;

    private static object? ToObject(YamlNode node) =>
        node switch
        {
            YamlScalarNode s => s.Value,
            YamlSequenceNode q => q.Children.Select(ToObject).ToList(),
            YamlMappingNode m => m.Children.ToDictionary(
                c => Key(c.Key),
                c => ToObject(c.Value),
                StringComparer.Ordinal
            ),
            _ => null,
        };

    private SiteConfigurationException Fail(YamlNode? node, string reason, Exception? inner = null) =>
        FailIn(_filePath, node, reason, inner);

    private static SiteConfigurationException FailIn(
        string path,
        YamlNode? node,
        string reason,
        Exception? inner = null
    ) => new(path, node is null ? 0 : (int)node.Start.Line, node is null ? 0 : (int)node.Start.Column, reason, inner);
}
