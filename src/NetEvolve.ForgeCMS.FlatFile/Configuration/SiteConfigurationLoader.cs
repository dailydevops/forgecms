namespace NetEvolve.ForgeCMS.FlatFile.Configuration;

using System.Globalization;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

/// <summary>Loads and validates <c>forgecms.yaml</c> from the content root and keeps the last valid configuration.</summary>
public sealed partial class SiteConfigurationLoader : ISiteConfigurationProvider
{
    private static readonly string[] SiteKeys = ["title", "baseUrl", "language"];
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
    private volatile SiteConfiguration? _current;

    /// <summary>Initializes a new instance of the <see cref="SiteConfigurationLoader"/> class.</summary>
    /// <param name="contentRoot">The content root that contains <c>forgecms.yaml</c>.</param>
    /// <param name="logger">The logger.</param>
    public SiteConfigurationLoader(string contentRoot, ILogger<SiteConfigurationLoader> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentRoot);
        ArgumentNullException.ThrowIfNull(logger);
        _filePath = Path.Combine(contentRoot, "forgecms.yaml");
        _logger = logger;
    }

    /// <summary>Gets the last valid configuration.</summary>
    /// <exception cref="InvalidOperationException">No configuration was loaded yet.</exception>
    public SiteConfiguration Current =>
        _current ?? throw new InvalidOperationException("The site configuration has not been loaded.");

    /// <summary>Loads the file. Use at startup.</summary>
    /// <exception cref="SiteConfigurationException">The file is missing or invalid.</exception>
    public void Load() => _current = Parse();

    /// <summary>Reloads the file. An invalid file is logged and the last valid configuration stays.</summary>
    /// <returns><see langword="true"/> when the new configuration was applied.</returns>
    public bool Reload()
    {
        try
        {
            _current = Parse();
            return true;
        }
        catch (SiteConfigurationException ex)
        {
            LogInvalid(_logger, ex.Message, ex);
            return false;
        }
    }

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
                throw Fail(node, $"Duplicate collection folder '{definition.Folder}'.");
            }

            definitions.Add(definition);
        }

        return new SiteConfiguration(title, baseUrl, definitions, sections, language);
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
                throw Fail(segmentNode.Key, "'pagingSegment' has no effect together with 'paging: query'.");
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
        new(
            _filePath,
            node is null ? 0 : (int)node.Start.Line,
            node is null ? 0 : (int)node.Start.Column,
            reason,
            inner
        );
}
