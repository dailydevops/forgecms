namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using System.Collections;
using System.Globalization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// The author profiles of one language and the items that name them: the rules both route indexes share. A post names
/// authors with <c>authors: [jane-doe]</c>; the identifier is the file name of the profile in slug form (see
/// <see cref="TermMap.Slug"/>), a post names at most <see cref="MaxAuthorsPerItem"/> and the site has at most
/// <see cref="MaxProfiles"/> profiles. The free-text key <c>author</c> is never read. Nothing in a file is an error: an
/// unusable profile, identifier, field or link is ignored and a <see cref="TermWarning"/> names the file.
/// </summary>
/// <remarks>
/// A profile publishes only name, <c>bio</c>, <c>avatar</c> and <c>links</c> of its front matter, as plain text without
/// control characters; links are absolute <c>http</c> or <c>https</c> addresses, the avatar is a site-relative address.
/// Encoding for output is the job of the renderer.
/// </remarks>
public sealed class AuthorMap
{
    /// <summary>The folder of the profile files below the content root.</summary>
    public const string Folder = "authors";

    /// <summary>The most authors one item names; the rest is ignored.</summary>
    public const int MaxAuthorsPerItem = 10;

    /// <summary>The most author profiles of a site (per language); the rest is ignored.</summary>
    public const int MaxProfiles = 1000;

    /// <summary>The longest display name in characters.</summary>
    public const int MaxNameLength = 100;

    /// <summary>The longest <c>bio</c> in characters.</summary>
    public const int MaxBioLength = 1000;

    /// <summary>The most links of a profile.</summary>
    public const int MaxLinks = 10;

    /// <summary>The longest link text in characters.</summary>
    public const int MaxLinkTitleLength = 100;

    /// <summary>The longest link address or avatar address in characters.</summary>
    public const int MaxAddressLength = 500;

    private const string Key = "authors";

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    private AuthorMap(IReadOnlyList<TermWarning> warnings) => Warnings = warnings;

    /// <summary>Gets the problems found while building, each with its file.</summary>
    public IReadOnlyList<TermWarning> Warnings { get; }

    /// <summary>Gets a map without profiles.</summary>
    public static AuthorMap Empty { get; } = new([]);

    /// <summary>Gets the valid identifiers the front matter names, without warnings and without duplicates.</summary>
    /// <param name="frontMatter">The front matter of an item.</param>
    /// <returns>The identifiers in order, at most <see cref="MaxAuthorsPerItem"/>; empty for a missing or unusable value.</returns>
    public static IReadOnlyList<string> Identifiers(IReadOnlyDictionary<string, object?> frontMatter)
    {
        ArgumentNullException.ThrowIfNull(frontMatter);
        return ReadIds(frontMatter, string.Empty, null);
    }

    /// <summary>Builds the map of one language.</summary>
    /// <param name="profiles">The visible profile files of the language.</param>
    /// <param name="fallback">
    /// The visible profile files of the default language: used for an identifier the language has no valid profile for;
    /// their problems are not reported again.
    /// </param>
    /// <param name="items">The published, publicly addressable items of the language.</param>
    /// <returns>The map.</returns>
    public static AuthorMap Build(
        IEnumerable<AuthorSource> profiles,
        IEnumerable<AuthorSource> fallback,
        IEnumerable<TermSource> items
    )
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(fallback);
        ArgumentNullException.ThrowIfNull(items);

        var warnings = new List<TermWarning>();
        var map = new AuthorMap(warnings);
        var siteWarned = false;
        foreach (var (list, report) in new[] { (profiles, true), (fallback, false) })
        {
            foreach (var source in list.OrderBy(s => s.Path.Value, StringComparer.Ordinal))
            {
                var sink = report ? warnings : null;
                if (Parse(source, sink) is not { } entry)
                {
                    continue;
                }

                if (map._entries.ContainsKey(entry.Id))
                {
                    if (report)
                    {
                        Add(
                            warnings,
                            ContentDiagnosticCodes.InvalidAuthorProfile,
                            $"Another file already is the profile '{entry.Id}'; this file is ignored.",
                            source.Path.Value,
                            ("kind", "duplicate"),
                            ("id", entry.Id)
                        );
                    }

                    continue;
                }

                if (map._entries.Count >= MaxProfiles)
                {
                    if (report && !siteWarned)
                    {
                        siteWarned = true;
                        Add(
                            warnings,
                            ContentDiagnosticCodes.AuthorLimitExceeded,
                            $"The site has more than {MaxProfiles} author profiles; this file and the rest are ignored.",
                            source.Path.Value,
                            ("kind", "site"),
                            ("limit", MaxProfiles.ToString(CultureInfo.InvariantCulture))
                        );
                    }

                    continue;
                }

                map._entries[entry.Id] = entry;
            }
        }

        foreach (var item in items.OrderBy(i => i.Path.Value, StringComparer.Ordinal))
        {
            foreach (var id in ReadIds(item.FrontMatter, item.Path.Value, warnings))
            {
                if (map._entries.TryGetValue(id, out var entry))
                {
                    entry.Items.Add(item);
                }
                else
                {
                    Add(
                        warnings,
                        ContentDiagnosticCodes.UnknownAuthor,
                        $"The author '{id}' has no profile; it is ignored.",
                        item.Path.Value,
                        ("id", id)
                    );
                }
            }
        }

        foreach (var entry in map._entries.Values)
        {
            entry.Items.Sort(TermMap.Compare);
        }

        return map;
    }

    /// <summary>Gets one page of the items of an author.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="page">The 1-based page number.</param>
    /// <param name="pageSize">The page size, from 1 to <see cref="CollectionDefinition.MaxPageSize"/>.</param>
    /// <returns>The author and the page (beyond the last page without paths); <see langword="null"/> for an unknown identifier.</returns>
    public AuthorListing? Listing(string id, int page, int pageSize)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, CollectionDefinition.MaxPageSize);

        if (!_entries.TryGetValue(id, out var entry))
        {
            return null;
        }

        var skip = (long)(page - 1) * pageSize;
        var paths =
            skip >= entry.Items.Count ? [] : entry.Items.Skip((int)skip).Take(pageSize).Select(i => i.Path).ToList();
        return new AuthorListing(entry.Summary(), new ListedItems(paths, entry.Items.Count));
    }

    /// <summary>Gets all authors, by name ignoring case, then by identifier.</summary>
    /// <returns>The authors; empty when there are none.</returns>
    public IReadOnlyList<AuthorSummary> Authors() =>
        [
            .. _entries
                .Values.Select(e => e.Summary())
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.Id, StringComparer.Ordinal),
        ];

    /// <summary>Drops authors, for example those whose address real content owns.</summary>
    /// <param name="ids">The identifiers.</param>
    public void Remove(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        foreach (var id in ids)
        {
            _ = _entries.Remove(id);
        }
    }

    private static List<string> ReadIds(
        IReadOnlyDictionary<string, object?> frontMatter,
        string file,
        List<TermWarning>? sink
    )
    {
        var ids = new List<string>();
        if (!frontMatter.TryGetValue(Key, out var value) || value is null)
        {
            return ids;
        }

        IEnumerable<object?> texts;
        switch (value)
        {
            case string single:
                texts = [single];
                break;
            case IEnumerable<object?> list:
                texts = list;
                break;
            default:
                Add(
                    sink,
                    ContentDiagnosticCodes.InvalidAuthor,
                    $"'{Key}' must be a text or a list of texts; it is ignored.",
                    file,
                    ("kind", "notTextOrList"),
                    ("key", Key)
                );
                return ids;
        }

        var seen = 0;
        foreach (var entry in texts)
        {
            if (++seen > MaxAuthorsPerItem)
            {
                Add(
                    sink,
                    ContentDiagnosticCodes.AuthorLimitExceeded,
                    $"'{Key}' names more than {MaxAuthorsPerItem} authors; the rest is ignored.",
                    file,
                    ("kind", "item"),
                    ("limit", MaxAuthorsPerItem.ToString(CultureInfo.InvariantCulture))
                );
                break;
            }

            var text = (entry as string)?.Trim();
            if (text is null || text.Length == 0 || text.Length > TermMap.MaxTermLength || TermMap.Slug(text) != text)
            {
                Add(
                    sink,
                    ContentDiagnosticCodes.InvalidAuthor,
                    entry is string
                        ? $"The author '{ContentDiagnosticText.Clean(Shorten(text))}' is not an identifier (lower-case letters, digits and '-', at most {TermMap.MaxTermLength} characters); it is ignored."
                        : "An author entry is not a text; it is ignored.",
                    file,
                    entry is string
                        ?
                        [
                            ("kind", "invalidEntry"),
                            ("value", Shorten(text)),
                            ("limit", TermMap.MaxTermLength.ToString(CultureInfo.InvariantCulture)),
                        ]
                        : [("kind", "notText"), ("key", Key)]
                );
                continue;
            }

            if (!ids.Contains(text, StringComparer.Ordinal))
            {
                ids.Add(text);
            }
        }

        return ids;
    }

    private static Entry? Parse(AuthorSource source, List<TermWarning>? sink)
    {
        var file = source.Path.Value;
        var id = source.Stem is null ? null : TermMap.Slug(source.Stem);
        if (id is null)
        {
            Add(
                sink,
                ContentDiagnosticCodes.InvalidAuthorProfile,
                "The file name gives no author identifier, or the file is not directly in the profile folder; the file is ignored.",
                file,
                ("kind", "identifier"),
                ("file", file)
            );
            return null;
        }

        var name =
            source.FrontMatter.TryGetValue("name", out var rawName) && rawName is string n ? Plain(n, false) : "";
        if (name.Length is 0 or > MaxNameLength)
        {
            Add(
                sink,
                ContentDiagnosticCodes.InvalidAuthorProfile,
                $"The profile needs a 'name' of 1 to {MaxNameLength} characters; the file is ignored.",
                file,
                ("kind", "name"),
                ("limit", MaxNameLength.ToString(CultureInfo.InvariantCulture))
            );
            return null;
        }

        string? bio = null;
        if (Optional(source.FrontMatter, "bio", out var rawBio, file, sink))
        {
            var plain = Plain((string)rawBio!, true);
            if (plain.Length > MaxBioLength)
            {
                Field(sink, file, "bio");
            }
            else if (plain.Length > 0)
            {
                bio = plain;
            }
        }

        Uri? avatar = null;
        if (Optional(source.FrontMatter, "avatar", out var rawAvatar, file, sink))
        {
            var text = ((string)rawAvatar!).Trim();
            if (IsSiteRelative(text))
            {
                avatar = new Uri(text, UriKind.Relative);
            }
            else if (text.Length > 0)
            {
                Field(sink, file, "avatar");
            }
        }

        return new Entry(id, name, bio, avatar, Links(source.FrontMatter, file, sink));
    }

    // A missing, null or empty value is "not set"; a value that is not a text is a problem of the field.
    private static bool Optional(
        IReadOnlyDictionary<string, object?> frontMatter,
        string key,
        out object? value,
        string file,
        List<TermWarning>? sink
    )
    {
        value = null;
        if (!frontMatter.TryGetValue(key, out var raw) || raw is null)
        {
            return false;
        }

        if (raw is not string)
        {
            Field(sink, file, key);
            return false;
        }

        value = raw;
        return true;
    }

    private static void Field(List<TermWarning>? sink, string file, string key) =>
        Add(
            sink,
            ContentDiagnosticCodes.InvalidAuthorProfile,
            $"The '{key}' of the profile is not valid; it is ignored.",
            file,
            ("kind", "field"),
            ("key", key)
        );

    private static List<AuthorLink> Links(
        IReadOnlyDictionary<string, object?> frontMatter,
        string file,
        List<TermWarning>? sink
    )
    {
        var links = new List<AuthorLink>();
        if (!frontMatter.TryGetValue("links", out var raw) || raw is null)
        {
            return links;
        }

        if (raw is not IEnumerable<object?> list)
        {
            LinkProblem(sink, file, "shape", "'links' must be a list of title and url pairs; it is ignored.");
            return links;
        }

        var seen = 0;
        foreach (var entry in list)
        {
            if (++seen > MaxLinks)
            {
                LinkProblem(sink, file, "limit", $"A profile has at most {MaxLinks} links; the rest is ignored.");
                break;
            }

            var title = Read(entry, "title") is string t ? Plain(t, false) : "";
            var text = Read(entry, "url") is string u ? u.Trim() : "";
            if (title.Length is 0 or > MaxLinkTitleLength)
            {
                LinkProblem(
                    sink,
                    file,
                    "title",
                    $"A link needs a title of 1 to {MaxLinkTitleLength} characters; it is ignored."
                );
            }
            else if (!IsHttp(text, out var url))
            {
                LinkProblem(
                    sink,
                    file,
                    "url",
                    $"The link '{ContentDiagnosticText.Clean(Shorten(text))}' is not an http or https address; it is ignored.",
                    text
                );
            }
            else
            {
                links.Add(new AuthorLink(title, url));
            }
        }

        return links;
    }

    private static object? Read(object? entry, string key)
    {
        if (entry is IDictionary map)
        {
            foreach (DictionaryEntry pair in map)
            {
                if (pair.Key is string k && k == key)
                {
                    return pair.Value;
                }
            }
        }

        return null;
    }

    private static void LinkProblem(
        List<TermWarning>? sink,
        string file,
        string kind,
        string message,
        string? value = null
    ) =>
        Add(
            sink,
            ContentDiagnosticCodes.InvalidAuthorLink,
            message,
            file,
            kind switch
            {
                "shape" => [("kind", kind), ("key", "links")],
                "limit" => [("kind", kind), ("limit", MaxLinks.ToString(CultureInfo.InvariantCulture))],
                "title" => [("kind", kind), ("limit", MaxLinkTitleLength.ToString(CultureInfo.InvariantCulture))],
                _ => [("kind", kind), ("value", Shorten(value))],
            }
        );

    private static bool IsHttp(string text, out Uri url)
    {
        url = null!;
        if (
            text.Length is 0 or > MaxAddressLength
            || !(
                text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            )
            || text.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))
            || !Uri.TryCreate(text, UriKind.Absolute, out var parsed)
            || parsed.Scheme is not ("http" or "https")
            || parsed.Host.Length == 0
            || parsed.UserInfo.Length > 0
        )
        {
            return false;
        }

        url = parsed;
        return true;
    }

    private static bool IsSiteRelative(string text) =>
        text.Length is > 1 and <= MaxAddressLength
        && text[0] == '/'
        && !text.Contains("//", StringComparison.Ordinal)
        && !text.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c is '\\' or '?' or '#' or '%')
        && !text.Split('/').Any(s => s is "." or "..");

    // Plain text for output: line breaks only where wanted, no control, format or separator character, no lone surrogate.
    private static string Plain(string text, bool multiline)
    {
        var builder = new System.Text.StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\r')
            {
                c = '\n';
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }
            }

            if (c == '\n' && multiline)
            {
                _ = builder.Append(c);
            }
            else if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = builder.Append(c).Append(text[++i]);
            }
            else if (
                !char.IsSurrogate(c)
                && CharUnicodeInfo.GetUnicodeCategory(c)
                    is not (
                        UnicodeCategory.Control
                        or UnicodeCategory.Format
                        or UnicodeCategory.LineSeparator
                        or UnicodeCategory.ParagraphSeparator
                    )
            )
            {
                _ = builder.Append(c);
            }
        }

        return builder.ToString().Trim();
    }

    private static void Add(
        List<TermWarning>? sink,
        string code,
        string message,
        string file,
        params (string Name, string Value)[] arguments
    ) => sink?.Add(new(code, message, file) { Arguments = ContentDiagnosticArguments.Of(arguments) });

    private static string Shorten(string? text) => text is { Length: > 80 } ? text[..80] + "..." : text ?? string.Empty;

    private sealed class Entry(string id, string name, string? bio, Uri? avatar, IReadOnlyList<AuthorLink> links)
    {
        internal string Id { get; } = id;

        internal List<TermSource> Items { get; } = [];

        internal AuthorSummary Summary() => new(Id, name, bio, avatar, links, Items.Count);
    }
}
