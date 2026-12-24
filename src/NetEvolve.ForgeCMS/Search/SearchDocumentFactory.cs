namespace NetEvolve.ForgeCMS.Search;

using System.Globalization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>
/// Turns one content path into a <see cref="SearchDocument"/>, or into nothing. Visibility comes only from the route
/// index (the rules of the sitemap): the item has a public address, the address resolves to a non-draft page of the
/// same path, the page belongs to the default language and to a configured collection (or is the start page). Limits
/// and failures never throw: they become diagnostic entries that name the file and no search text.
/// </summary>
internal static class SearchDocumentFactory
{
    // The Markdown handed to the parser is bounded as the link check bounds it.
    private const int MaxMarkdownLength = 1 << 20;

    internal sealed record Result(SearchDocument? Document, IReadOnlyList<ContentDiagnosticEntry> Entries);

    /// <summary>Gets the path of the start page, or <see langword="null"/> when the site has none.</summary>
    internal static async ValueTask<ContentPath?> StartPageAsync(IContentRouteIndex routes, CancellationToken ct) =>
        await routes.ResolveAsync("/", ct).ConfigureAwait(false) is PageRoute { IsDraft: false } page
            ? page.Path
            : null;

    internal static async ValueTask<Result> CreateAsync(
        SiteConfiguration site,
        IContentRouteIndex routes,
        IContentStore store,
        ContentPath path,
        ContentPath? startPage,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (!await IsPublicAsync(site, routes, path, startPage, ct).ConfigureAwait(false))
        {
            return new(null, []);
        }

        var entries = new List<ContentDiagnosticEntry>();
        try
        {
            var item = await store.GetAsync(path, ct).ConfigureAwait(false);
            if (item is null or { Draft: true })
            {
                return new(null, []);
            }

            var title = Cut(item.Title, SearchLimits.MaxTitleLength, out var titleCut);
            if (titleCut)
            {
                entries.Add(Limit(path, "title", SearchLimits.MaxTitleLength));
            }

            var tags = Tags(item.Metadata, entries, path);
            var markdown = item.Body.Length > MaxMarkdownLength ? item.Body[..MaxMarkdownLength] : item.Body;
            var body = SearchTextExtractor.Extract(markdown, SearchLimits.MaxBodyLength, out var bodyCut);
            if (bodyCut || markdown.Length < item.Body.Length)
            {
                entries.Add(Limit(path, "body", SearchLimits.MaxBodyLength));
            }

            return new(
                new SearchDocument
                {
                    Path = path,
                    Title = title,
                    Body = body,
                    Tags = tags,
                    Date = item.Date,
                },
                entries
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new(null, [Failed(path)]);
        }
    }

    internal static ContentDiagnosticEntry DocumentLimit(ContentPath path) =>
        Limit(path, "documents", SearchLimits.MaxDocuments);

    internal static async ValueTask<bool> IsPublicAsync(
        SiteConfiguration site,
        IContentRouteIndex routes,
        ContentPath path,
        ContentPath? startPage,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (await routes.GetAddressAsync(path, ct).ConfigureAwait(false) is not { IsDraft: false } address)
        {
            return false;
        }

        if (
            await routes.ResolveAsync(address.Address, ct).ConfigureAwait(false)
                is not PageRoute { IsDraft: false } page
            || !string.Equals(page.Path.Value, path.Value, StringComparison.Ordinal)
        )
        {
            return false;
        }

        if (
            page.Language is { } language
            && !string.Equals(language, site.Language, StringComparison.OrdinalIgnoreCase)
        )
        {
            return false;
        }

        return (startPage is { } start && string.Equals(start.Value, path.Value, StringComparison.Ordinal))
            || site.Collections.Any(c => string.Equals(c.Name, page.Collection, StringComparison.Ordinal));
    }

    private static List<string> Tags(
        IReadOnlyDictionary<string, object?> metadata,
        List<ContentDiagnosticEntry> entries,
        ContentPath path
    )
    {
        var value = metadata.GetValueOrDefault("tags");
        var raw = value is string single ? [single] : value as IEnumerable<object?> ?? [];
        var tags = new List<string>();
        var tooMany = false;
        var tagCut = false;
        foreach (var entry in raw)
        {
            if (entry is not string text || text.Trim() is not { Length: > 0 } tag)
            {
                continue;
            }

            if (tags.Count == SearchLimits.MaxTags)
            {
                tooMany = true;
                break;
            }

            tags.Add(Cut(tag, SearchLimits.MaxTagLength, out var wasCut));
            tagCut |= wasCut;
        }

        if (tagCut)
        {
            entries.Add(Limit(path, "tag", SearchLimits.MaxTagLength));
        }

        if (tooMany)
        {
            entries.Add(Limit(path, "tags", SearchLimits.MaxTags));
        }

        return tags;
    }

    private static string Cut(string text, int max, out bool cut)
    {
        cut = text.Length > max;
        if (!cut)
        {
            return text;
        }

        return char.IsHighSurrogate(text[max - 1]) ? text[..(max - 1)] : text[..max];
    }

    private static ContentDiagnosticEntry Limit(ContentPath path, string kind, int limit)
    {
        var number = limit.ToString(CultureInfo.InvariantCulture);
        return new(
            ContentDiagnosticSeverity.Warning,
            ContentDiagnosticCodes.SearchLimitExceeded,
            path.Value,
            null,
            null,
            kind switch
            {
                "documents" => $"The search index holds at most {number} documents; this item is not searchable.",
                "body" => $"The text is longer than {number} characters; only the beginning is searchable.",
                "title" => $"The title is longer than {number} characters; only the beginning is searchable.",
                "tag" => $"A tag is longer than {number} characters; only the beginning of it is searchable.",
                _ => $"The item has more than {number} tags; only the first {number} are searchable.",
            }
        )
        {
            Arguments = ContentDiagnosticArguments.Of(("kind", kind), ("file", path.Value), ("limit", number)),
        };
    }

    private static ContentDiagnosticEntry Failed(ContentPath path) =>
        new(
            ContentDiagnosticSeverity.Warning,
            ContentDiagnosticCodes.SearchIndexingFailed,
            path.Value,
            null,
            null,
            "This item could not be indexed and is not searchable."
        )
        {
            Arguments = ContentDiagnosticArguments.Of(("file", path.Value)),
        };
}
