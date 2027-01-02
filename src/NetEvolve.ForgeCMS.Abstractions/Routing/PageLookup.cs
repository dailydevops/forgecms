namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>
/// Maps the files of one collection folder to URLs (page lookup, FR-17). Pure function: no file access.
/// Precedence per URL: rank 1 <c>a/b/index.md</c>, rank 2 <c>a/b.md</c>, rank 3 section overview.
/// </summary>
internal static partial class PageLookup
{
    private const string IndexFile = "index.md";
    private const string SectionFile = "_index.md";

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}-")]
    private static partial Regex DatePrefix();

    /// <summary>Builds the route table of a collection.</summary>
    /// <param name="collection">The collection definition.</param>
    /// <param name="files">The files below the collection folder, with already parsed front matter.</param>
    /// <param name="reserved">The reserved prefixes (fixed and host) a permalink must not lie below; <see langword="null"/> means only the fixed ones.</param>
    /// <param name="at">
    /// The instant <c>publishAt</c> is evaluated against; <see langword="null"/> means "not evaluated yet", and a page
    /// with a valid <c>publishAt</c> is hidden like a draft.
    /// </param>
    /// <returns>
    /// The route table and the warnings for ignored files. A URL that several pages of a <c>{slug}</c> collection
    /// claim is left out of the table and reported as <see cref="PageLookupWarning.DuplicateRoute"/>.
    /// </returns>
    public static PageLookupResult Build(
        CollectionDefinition collection,
        IEnumerable<PageLookupFile> files,
        ReservedPrefixSet? reserved = null,
        DateTimeOffset? at = null
    )
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(files);

        var pattern = collection.UrlPattern.Value;
        var isSlug = pattern.Contains("{slug}", StringComparison.Ordinal);
        var kept = files.Where(f => !IsIgnored(f.RelativePath)).ToList();
        var sections = kept.Where(f => NameOf(f.RelativePath) == SectionFile)
            .ToDictionary(f => DirOf(f.RelativePath), StringComparer.Ordinal);
        var warnings = new List<PageLookupWarning>();
        var entries = new List<PageLookupEntry>();
        var hiddenPages = new HashSet<string>(StringComparer.Ordinal);

        string Fill(string value) => FillPattern(pattern, value);

        string UrlOf(string path)
        {
            var dir = DirOf(path);
            var name = NameOf(path)[..^3];
            if (name == "index")
            {
                return Fill(isSlug ? LastSegment(dir) : dir);
            }

            if (isSlug)
            {
                return Fill(DatePrefix().Replace(name, string.Empty));
            }

            return Fill(dir.Length == 0 ? name : dir + "/" + name);
        }

        ContentPath Full(string relative) =>
            new(relative.Length == 0 ? collection.Folder : collection.Folder + "/" + relative);

        PageLookupSection? SectionFor(string dir) =>
            Ancestors(dir)
                .Reverse()
                .Where(sections.ContainsKey)
                .Select(d => sections[d])
                .Select(Section)
                .FirstOrDefault();

        PageLookupSection Section(PageLookupFile f) => new(Full(f.RelativePath), f.FrontMatter, f.Body);

        var pages = kept.Where(f =>
                f.RelativePath.EndsWith(".md", StringComparison.Ordinal) && NameOf(f.RelativePath) != SectionFile
            )
            .GroupBy(f => UrlOf(f.RelativePath), StringComparer.Ordinal)
            .ToList();

        var served = new Dictionary<string, PageLookupFile>(StringComparer.Ordinal);
        foreach (var group in pages)
        {
            var ordered = group
                .OrderBy(f => NameOf(f.RelativePath) == IndexFile ? 0 : 1)
                .ThenBy(f => f.RelativePath, StringComparer.Ordinal)
                .ToList();
            if (isSlug && ordered.Count > 1)
            {
                // The route is claimed more than once: none of the claimants serves it.
                var claimants = ordered.Select(f => f.RelativePath).Order(StringComparer.Ordinal).ToList();
                warnings.Add(
                    new(
                        PageLookupWarning.DuplicateRoute,
                        $"Route '{group.Key}' is claimed by several files and is not served: {string.Join(", ", claimants)}.",
                        claimants[0]
                    )
                    {
                        Arguments = ContentDiagnosticArguments.Of(
                            ("kind", "files"),
                            ("route", group.Key),
                            ("files", string.Join(", ", claimants))
                        ),
                    }
                );
                continue;
            }

            var winner = ordered[0];
            served[group.Key] = winner;
            warnings.AddRange(
                ordered
                    .Skip(1)
                    .Select(f => new PageLookupWarning(
                        PageLookupWarning.IgnoredPage,
                        $"'{f.RelativePath}' is ignored: '{winner.RelativePath}' serves '{group.Key}'.",
                        f.RelativePath
                    )
                    {
                        Arguments = ContentDiagnosticArguments.Of(
                            ("kind", "page"),
                            ("file", f.RelativePath),
                            ("winner", winner.RelativePath),
                            ("route", group.Key)
                        ),
                    })
            );

            var meta = Cascade(winner, sections);
            string? permalink = null;
            if (winner.FrontMatter.TryGetValue("permalink", out var rawPermalink))
            {
                if (PermalinkRules.CheckKey(rawPermalink, reserved) is { } reasonKey)
                {
                    warnings.Add(
                        new(
                            PageLookupWarning.InvalidPermalink,
                            $"Permalink {PermalinkRules.Show(rawPermalink)} of '{winner.RelativePath}' is ignored: {PermalinkRules.ReasonText(reasonKey)}.",
                            winner.RelativePath
                        )
                        {
                            Arguments = ContentDiagnosticArguments.Of(
                                ("kind", "ignored"),
                                ("file", winner.RelativePath),
                                ("value", PermalinkRules.Show(rawPermalink)),
                                ("reason", reasonKey)
                            ),
                        }
                    );
                }
                else
                {
                    permalink = PermalinkRules.Normalize((string)rawPermalink!);
                }
            }

            // publishAt counts only with draft: false and only from the page's own front matter (never the cascade).
            var draft = IsDraft(meta);
            var invalidPublishAt = false;
            DateTimeOffset? publishAt = null;
            if (winner.FrontMatter.TryGetValue("publishAt", out var rawPublishAt) && rawPublishAt is not null)
            {
                if (rawPublishAt is string text && PublishAtRules.TryParse(text, out var instant))
                {
                    publishAt = draft ? null : instant;
                }
                else
                {
                    invalidPublishAt = true;
                    warnings.Add(
                        new(
                            PageLookupWarning.InvalidPublishAt,
                            $"The publishAt {PermalinkRules.Show(rawPublishAt)} of '{winner.RelativePath}' is not a valid ISO 8601 date or time; the page stays hidden like a draft.",
                            winner.RelativePath
                        )
                        {
                            Arguments = ContentDiagnosticArguments.Of(
                                ("kind", "stored"),
                                ("file", winner.RelativePath),
                                ("value", PermalinkRules.Show(rawPublishAt))
                            ),
                        }
                    );
                }
            }

            if (
                !draft
                && winner.FrontMatter.TryGetValue("status", out var rawStatus)
                && rawStatus is string status
                && status.Equals("review", StringComparison.OrdinalIgnoreCase)
            )
            {
                warnings.Add(
                    new(
                        PageLookupWarning.ReviewStatusContradiction,
                        $"The page '{winner.RelativePath}' has status: review but draft: false; it is published and the status is ignored.",
                        winner.RelativePath
                    )
                    {
                        Arguments = ContentDiagnosticArguments.Of(("file", winner.RelativePath)),
                    }
                );
            }

            var hidden = draft || invalidPublishAt || (publishAt is { } due && (at is not { } now || due > now));
            if (hidden)
            {
                _ = hiddenPages.Add(winner.RelativePath);
            }

            var aliases = new List<string>();
            if (winner.FrontMatter.TryGetValue("aliases", out var rawAliases))
            {
                var problems = new List<AliasProblem>();
                aliases = AliasRules.Read(rawAliases, reserved, problems);
                warnings.AddRange(
                    problems.Select(p => new PageLookupWarning(
                        PageLookupWarning.InvalidAlias,
                        $"{p.Message} in '{winner.RelativePath}'.",
                        winner.RelativePath
                    )
                    {
                        Arguments =
                            p.Kind == "limit"
                                ? ContentDiagnosticArguments.Of(
                                    ("kind", "limit"),
                                    ("file", winner.RelativePath),
                                    ("limit", AliasRules.MaxPerPage.ToString(CultureInfo.InvariantCulture))
                                )
                                : ContentDiagnosticArguments.Of(
                                    ("kind", "value"),
                                    ("file", winner.RelativePath),
                                    ("value", p.Value ?? string.Empty),
                                    ("reason", p.Reason ?? string.Empty)
                                ),
                    })
                );
            }

            var name = NameOf(winner.RelativePath)[..^3];
            var dir = DirOf(winner.RelativePath);
            var isRoot = name == "index" && dir.Length == 0;
            var fallback =
                isRoot ? collection.Name
                : name == "index" ? LastSegment(dir)
                : isSlug ? DatePrefix().Replace(name, string.Empty)
                : name;
            entries.Add(
                new(
                    group.Key,
                    PageLookupKind.Page,
                    Full(winner.RelativePath),
                    TitleOf(meta, fallback, isRoot),
                    hidden,
                    meta,
                    SectionFor(dir),
                    permalink,
                    aliases,
                    publishAt
                )
            );

            if (name == "index")
            {
                var pageUrl = group.Key == "/" ? string.Empty : group.Key;
                entries.AddRange(
                    kept.Where(f =>
                            !f.RelativePath.EndsWith(".md", StringComparison.Ordinal) && DirOf(f.RelativePath) == dir
                        )
                        .Select(f => new PageLookupEntry(
                            pageUrl + "/" + NameOf(f.RelativePath),
                            PageLookupKind.PageAsset,
                            Full(f.RelativePath),
                            NameOf(f.RelativePath),
                            false,
                            f.FrontMatter,
                            null
                        ))
                );
            }
        }

        var overviewDirs = served
            .Values.Where(f => !hiddenPages.Contains(f.RelativePath))
            .SelectMany(f => isSlug ? [string.Empty] : Ancestors(DirOf(f.RelativePath)))
            .Distinct(StringComparer.Ordinal);
        foreach (var dir in overviewDirs)
        {
            var url = Fill(dir);
            _ = sections.TryGetValue(dir, out var section);
            if (served.TryGetValue(url, out var page))
            {
                if (section is not null && NameOf(page.RelativePath) != IndexFile)
                {
                    warnings.Add(
                        new(
                            PageLookupWarning.IgnoredOverview,
                            $"'{section.RelativePath}' is ignored: page '{page.RelativePath}' serves '{url}'.",
                            section.RelativePath
                        )
                        {
                            Arguments = ContentDiagnosticArguments.Of(
                                ("kind", "overview"),
                                ("file", section.RelativePath),
                                ("winner", page.RelativePath),
                                ("route", url)
                            ),
                        }
                    );
                }

                continue;
            }

            var fallback = dir.Length == 0 ? collection.Name : LastSegment(dir);
            var meta = section?.FrontMatter ?? new Dictionary<string, object?>();
            entries.Add(
                new(
                    url,
                    PageLookupKind.SectionOverview,
                    Full(section?.RelativePath ?? dir),
                    meta.TryGetValue("title", out var t) && t is string title
                        ? title
                        : DefaultTitle(fallback, dir.Length == 0),
                    false,
                    meta,
                    section is null ? null : Section(section)
                )
            );
        }

        return new(
            [.. entries.OrderBy(e => e.Route, StringComparer.Ordinal)],
            [.. warnings.OrderBy(w => w.Path, StringComparer.Ordinal)]
        );

        static string TitleOf(Dictionary<string, object?> meta, string fallback, bool isRoot) =>
            meta.TryGetValue("title", out var t) && t is string s ? s : DefaultTitle(fallback, isRoot);
    }

    /// <summary>The route of the collection root, the address of its overview.</summary>
    /// <param name="collection">The collection definition.</param>
    /// <returns>The route without trailing slash; the root is <c>/</c>.</returns>
    internal static string RootRoute(CollectionDefinition collection) =>
        FillPattern(collection.UrlPattern.Value, string.Empty);

    private static string FillPattern(string pattern, string value) =>
        pattern.Replace("{path}", value, StringComparison.Ordinal).Replace("{slug}", value, StringComparison.Ordinal)
            is { Length: > 1 } url
            ? url.TrimEnd('/') is { Length: > 0 } trimmed
                ? trimmed
                : "/"
            : "/";

    private static string DefaultTitle(string name, bool isRoot)
    {
        if (isRoot)
        {
            return name;
        }

        var text = name.Replace('-', ' ').Replace('_', ' ');
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }

    private static bool IsDraft(Dictionary<string, object?> meta) =>
        meta.TryGetValue("draft", out var d)
        && d switch
        {
            bool b => b,
            string s => bool.TryParse(s, out var parsed) && parsed,
            _ => false,
        };

    private static Dictionary<string, object?> Cascade(PageLookupFile page, Dictionary<string, PageLookupFile> sections)
    {
        var meta = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var dir in Ancestors(DirOf(page.RelativePath)))
        {
            if (
                sections.TryGetValue(dir, out var section)
                && section.FrontMatter.TryGetValue("cascade", out var cascade)
                && cascade is IDictionary map
            )
            {
                foreach (DictionaryEntry entry in map)
                {
                    meta[entry.Key.ToString()!] = entry.Value;
                }
            }
        }

        foreach (var (key, value) in page.FrontMatter)
        {
            meta[key] = value;
        }

        return meta;
    }

    /// <summary>The folder itself and all parents, from the root (empty string) down.</summary>
    private static IEnumerable<string> Ancestors(string dir)
    {
        yield return string.Empty;
        var current = string.Empty;
        foreach (var segment in dir.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            current = current.Length == 0 ? segment : current + "/" + segment;
            yield return current;
        }
    }

    private static bool IsIgnored(string path)
    {
        var name = NameOf(path);
        return path.Split('/').Any(s => s.StartsWith('.', StringComparison.Ordinal))
            || (name.StartsWith('_', StringComparison.Ordinal) && name != SectionFile);
    }

    private static string DirOf(string path) =>
        path.LastIndexOf('/', StringComparison.Ordinal) is var i and >= 0 ? path[..i] : string.Empty;

    private static string NameOf(string path) => path[(path.LastIndexOf('/', StringComparison.Ordinal) + 1)..];

    private static string LastSegment(string dir) => NameOf(dir);
}
