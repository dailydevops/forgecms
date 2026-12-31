namespace NetEvolve.ForgeCMS.Admin.Diagnostics;

using System.Collections.Frozen;
using System.Text;
using Microsoft.Extensions.Localization;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>
/// Builds the localized text of a diagnostic entry from its code and its named arguments. The table below is the
/// contract documented in <c>docs/diagnostics.md</c>; a test keeps both and the resources in step. Code, kind and
/// reason decide only which row or text is used, through this closed table: a value from content is never used as a
/// resource key and never as a format string.
/// </summary>
internal static class DiagnosticTexts
{
    /// <summary>One row of the table: a code, its <c>kind</c> (or <see langword="null"/>) and the argument names.</summary>
    internal sealed record Row(string Code, string? Kind, string[] Arguments)
    {
        /// <summary>The key of the text in the resources.</summary>
        internal string Key => Kind is null ? $"Diag.{Code}" : $"Diag.{Code}.{Kind}";
    }

    private static Row R(string code, string? kind, params string[] arguments) => new(code, kind, arguments);

    /// <summary>All rows, in the order of the documentation.</summary>
    internal static readonly IReadOnlyList<Row> Rows =
    [
        R(ContentDiagnosticCodes.InvalidFrontMatter, null, "file", "detail"),
        R(ContentDiagnosticCodes.IgnoredFile, "page", "file", "winner", "route"),
        R(ContentDiagnosticCodes.IgnoredFile, "overview", "file", "winner", "route"),
        R(ContentDiagnosticCodes.DuplicateRoute, "files", "route", "files"),
        R(ContentDiagnosticCodes.DuplicateRoute, "collections", "route", "files"),
        R(ContentDiagnosticCodes.DuplicateRoute, "draft", "address"),
        R(ContentDiagnosticCodes.InvalidPermalink, "ignored", "file", "value", "reason"),
        R(ContentDiagnosticCodes.InvalidPermalink, "draft", "reason"),
        R(ContentDiagnosticCodes.PermalinkCollision, "stored", "address", "files"),
        R(ContentDiagnosticCodes.PermalinkCollision, "draft", "address"),
        R(ContentDiagnosticCodes.PermalinkCollision, "draftFile", "file", "address"),
        R(ContentDiagnosticCodes.InvalidAlias, "value", "file", "value", "reason"),
        R(ContentDiagnosticCodes.InvalidAlias, "limit", "file", "limit"),
        R(ContentDiagnosticCodes.InvalidAlias, "total", "file", "count", "limit"),
        R(ContentDiagnosticCodes.InvalidPublishAt, "stored", "file", "value"),
        R(ContentDiagnosticCodes.InvalidPublishAt, "draft", "file", "value"),
        R(ContentDiagnosticCodes.ReviewStatusContradiction, null, "file"),
        R(ContentDiagnosticCodes.AliasCollision, "existing", "alias", "file"),
        R(ContentDiagnosticCodes.AliasCollision, "several", "alias", "files"),
        R(ContentDiagnosticCodes.AssetNotMoved, "stored", "file", "permalink", "reason"),
        R(ContentDiagnosticCodes.AssetNotMoved, "draft", "file", "permalink", "reason"),
        R(ContentDiagnosticCodes.SymbolicLink, "ignored", "file"),
        R(ContentDiagnosticCodes.SymbolicLink, "blocked", "file", "detail"),
        R(ContentDiagnosticCodes.MissingFolder, null, "file"),
        R(ContentDiagnosticCodes.Unreadable, null, "file", "detail"),
        R(ContentDiagnosticCodes.InvalidPath, null, "file"),
        R(ContentDiagnosticCodes.BrokenInternalLink, "link", "reason", "target", "line"),
        R(ContentDiagnosticCodes.BrokenInternalLink, "a", "reason", "target", "line"),
        R(ContentDiagnosticCodes.BrokenAssetReference, "link", "reason", "target", "line"),
        R(ContentDiagnosticCodes.BrokenAssetReference, "image", "reason", "target", "line"),
        R(ContentDiagnosticCodes.BrokenAssetReference, "a", "reason", "target", "line"),
        R(ContentDiagnosticCodes.BrokenAssetReference, "img", "reason", "target", "line"),
        R(ContentDiagnosticCodes.BrokenAssetReference, "source", "reason", "target", "line"),
        R(ContentDiagnosticCodes.BrokenAssetReference, "video", "reason", "target", "line"),
        R(ContentDiagnosticCodes.BrokenAssetReference, "audio", "reason", "target", "line"),
        R(ContentDiagnosticCodes.RouteIndexRefreshFailed, null, "file", "detail"),
        R(ContentDiagnosticCodes.LinkCheckLimit, null, "reason"),
        R(ContentDiagnosticCodes.UnknownDirective, null, "name", "line"),
        R(ContentDiagnosticCodes.UnknownSlot, "page", "slot"),
        R(ContentDiagnosticCodes.UnknownSlot, "collection", "slot"),
        R(ContentDiagnosticCodes.DirectiveLimit, null, "maxDepth", "maxDirectives"),
        R(ContentDiagnosticCodes.InvalidTerm, "notTextOrList", "key"),
        R(ContentDiagnosticCodes.InvalidTerm, "invalidEntry", "key", "value", "limit"),
        R(ContentDiagnosticCodes.InvalidTerm, "notText", "key"),
        R(ContentDiagnosticCodes.TermLimitExceeded, "item", "key", "limit"),
        R(ContentDiagnosticCodes.TermLimitExceeded, "site", "key", "limit", "name"),
        R(
            ContentDiagnosticCodes.TermSpellingCollision,
            null,
            "key",
            "first",
            "firstFile",
            "second",
            "secondFile",
            "address"
        ),
        R(ContentDiagnosticCodes.TermAddressCollision, null, "address"),
        R(ContentDiagnosticCodes.InvalidAuthorProfile, "identifier", "file"),
        R(ContentDiagnosticCodes.InvalidAuthorProfile, "name", "limit"),
        R(ContentDiagnosticCodes.InvalidAuthorProfile, "field", "key"),
        R(ContentDiagnosticCodes.InvalidAuthorProfile, "duplicate", "id"),
        R(ContentDiagnosticCodes.InvalidAuthor, "notTextOrList", "key"),
        R(ContentDiagnosticCodes.InvalidAuthor, "invalidEntry", "value", "limit"),
        R(ContentDiagnosticCodes.InvalidAuthor, "notText", "key"),
        R(ContentDiagnosticCodes.UnknownAuthor, null, "id"),
        R(ContentDiagnosticCodes.InvalidAuthorLink, "shape", "key"),
        R(ContentDiagnosticCodes.InvalidAuthorLink, "limit", "limit"),
        R(ContentDiagnosticCodes.InvalidAuthorLink, "title", "limit"),
        R(ContentDiagnosticCodes.InvalidAuthorLink, "url", "value"),
        R(ContentDiagnosticCodes.AuthorLimitExceeded, "item", "limit"),
        R(ContentDiagnosticCodes.AuthorLimitExceeded, "site", "limit"),
        R(ContentDiagnosticCodes.AuthorAddressCollision, null, "address"),
        R(ContentDiagnosticCodes.InvalidOwner, null, "file"),
        R(ContentDiagnosticCodes.BrokenExternalLink, null, "link", "status", "line"),
        R(ContentDiagnosticCodes.UnreachableExternalLink, "status", "link", "status", "line"),
        R(ContentDiagnosticCodes.UnreachableExternalLink, "plain", "link", "line"),
        R(ContentDiagnosticCodes.BlockedExternalLink, null, "link", "reason", "line"),
        R(ContentDiagnosticCodes.DocumentShadowed, "file", "address", "file"),
        R(ContentDiagnosticCodes.DocumentShadowed, "alias", "address", "target"),
        R(ContentDiagnosticCodes.DocumentShadowed, "overview", "address", "name"),
        R(ContentDiagnosticCodes.DocumentShadowed, "term", "address"),
        R(ContentDiagnosticCodes.DocumentShadowed, "file.plugin", "address", "plugin", "file"),
        R(ContentDiagnosticCodes.DocumentShadowed, "alias.plugin", "address", "plugin", "target"),
        R(ContentDiagnosticCodes.DocumentShadowed, "overview.plugin", "address", "plugin", "name"),
        R(ContentDiagnosticCodes.DocumentShadowed, "term.plugin", "address", "plugin"),
        R(ContentDiagnosticCodes.InvalidCompanion, "tooLarge", "file", "limit"),
        R(ContentDiagnosticCodes.InvalidCompanion, "unreadable", "file", "detail"),
        R(ContentDiagnosticCodes.InvalidCompanion, "noContentType", "file"),
        R(ContentDiagnosticCodes.DisallowedMediaType, null, "file", "mediaType"),
        R(ContentDiagnosticCodes.AuditWriteFailed, null, "file"),
        R(ContentDiagnosticCodes.MetricsFileDamaged, null, "file", "reason"),
        R(ContentDiagnosticCodes.SitemapTruncated, null, "limit"),
        R(ContentDiagnosticCodes.SearchShadowed, null, "address", "file"),
        R(ContentDiagnosticCodes.SearchLimitExceeded, "documents", "file", "limit"),
        R(ContentDiagnosticCodes.SearchLimitExceeded, "body", "file", "limit"),
        R(ContentDiagnosticCodes.SearchLimitExceeded, "title", "file", "limit"),
        R(ContentDiagnosticCodes.SearchLimitExceeded, "tag", "file", "limit"),
        R(ContentDiagnosticCodes.SearchLimitExceeded, "tags", "file", "limit"),
        R(ContentDiagnosticCodes.SearchIndexingFailed, null, "file"),
        R(ContentDiagnosticCodes.InvalidShowToc, null, "file"),
        R(ContentDiagnosticCodes.InvalidSeries, "name", "file", "limit"),
        R(ContentDiagnosticCodes.InvalidSeries, "order", "file"),
        R(ContentDiagnosticCodes.ReadingAidsLimitExceeded, "collection", "collection", "limit"),
        R(ContentDiagnosticCodes.ReadingAidsLimitExceeded, "toc", "file", "limit"),
        R(ContentDiagnosticCodes.UnknownLanguage, "suffix", "file", "marker"),
        R(ContentDiagnosticCodes.UnknownLanguage, "folder", "file", "marker"),
        R(ContentDiagnosticCodes.ConflictingLanguage, null, "file", "suffix", "folder"),
        R(ContentDiagnosticCodes.LanguagePrefixCollision, null, "file", "address", "prefix"),
        R(ContentDiagnosticCodes.RobotsRuleInvalid, null, "plugin", "reason"),
        R(ContentDiagnosticCodes.RobotsRulesTruncated, null, "limit"),
        R(ContentDiagnosticCodes.RobotsFileHidden, null, "file", "address"),
        R(ContentDiagnosticCodes.SeoImageInvalid, "default", "value"),
        R(ContentDiagnosticCodes.SeoImageInvalid, "page", "page"),
    ];

    /// <summary>The stable reason keys; the resource of each is <c>Reason.&lt;key&gt;</c>.</summary>
    internal static readonly IReadOnlyList<string> Reasons =
    [
        "notString",
        "tooLong",
        "noLeadingSlash",
        "invalidUnicode",
        "forbiddenCharacter",
        "percentEscape",
        "emptySegment",
        "dotSegment",
        "reserved",
        "notStringOrList",
        "invalidTarget",
        "noPage",
        "noAsset",
        "invalid",
        "userInfo",
        "ipLiteral",
        "port",
        "address",
        "redirect",
        "bodyCut",
        "linkLimit",
        "robotsAgent",
        "robotsPath",
        "robotsKind",
    ];

    private static readonly FrozenDictionary<(string, string?), Row> ByCode = Rows.ToFrozenDictionary(r =>
        (r.Code, r.Kind)
    );

    private static readonly FrozenSet<string> CoreCodes = Rows.Select(static r => r.Code)
        .ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, string> ReasonResources = Reasons.ToFrozenDictionary(
        r => r,
        r => $"Reason.{r}",
        StringComparer.Ordinal
    );

    /// <summary>
    /// Gets the text to show for an entry: the localized text when the code, the kind and every value are known and
    /// the resource exists, otherwise the English <see cref="ContentDiagnosticEntry.Message"/>. The result is plain
    /// text; the caller outputs it encoded.
    /// </summary>
    /// <param name="localizer">The localizer of the diagnostics resources.</param>
    /// <param name="entry">The entry.</param>
    /// <returns>The text.</returns>
    internal static string Of(IStringLocalizer localizer, ContentDiagnosticEntry entry) =>
        Of(localizer, entry, plugins: null);

    /// <summary>
    /// Gets the text to show for an entry. The table of the core comes first; the texts of plugins are asked only for a code
    /// that has no row in the core table, so a plugin never changes the text of a core code.
    /// </summary>
    /// <param name="localizer">The localizer of the diagnostics resources.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="plugins">The texts of the plugins, or <see langword="null"/>.</param>
    /// <returns>The text.</returns>
    internal static string Of(IStringLocalizer localizer, ContentDiagnosticEntry entry, PluginDiagnosticTexts? plugins)
    {
        var values = entry.Arguments.Values;
        _ = values.TryGetValue("kind", out var kind);

        // A document of a plugin carries the argument "plugin"; the row of the same kind with the suffix ".plugin" names it.
        if (kind is not null && values.ContainsKey("plugin") && ByCode.ContainsKey((entry.Code, kind + ".plugin")))
        {
            kind += ".plugin";
        }

        if (!ByCode.TryGetValue((entry.Code, kind), out var row) && !ByCode.TryGetValue((entry.Code, null), out row))
        {
            return !CoreCodes.Contains(entry.Code) && plugins is not null ? plugins.Of(entry) : entry.Message;
        }

        var template = localizer[row.Key];
        return template.ResourceNotFound
            ? entry.Message
            : Fill(template.Value, name => CoreValue(localizer, values, name)) ?? entry.Message;
    }

    // The value "reason" is replaced by the localized text of a known reason key; null when a value or a reason is missing.
    private static string? CoreValue(
        IStringLocalizer localizer,
        IReadOnlyDictionary<string, string> values,
        string name
    )
    {
        if (!values.TryGetValue(name, out var value))
        {
            return null;
        }

        if (name != "reason")
        {
            return value;
        }

        if (!ReasonResources.TryGetValue(value, out var resource))
        {
            return null;
        }

        var reason = localizer[resource];
        return reason.ResourceNotFound ? null : reason.Value;
    }

    // One pass over the template: {name} is replaced by what the resolver returns, the value is never scanned again.
    // Null when the resolver has no value.
    internal static string? Fill(string template, Func<string, string?> resolve)
    {
        var result = new StringBuilder(template.Length + 64);
        var i = 0;
        while (i < template.Length)
        {
            var open = template.IndexOf('{', i, StringComparison.Ordinal);
            var close = open < 0 ? -1 : template.IndexOf('}', open + 1, StringComparison.Ordinal);
            if (close < 0)
            {
                _ = result.Append(template, i, template.Length - i);
                break;
            }

            _ = result.Append(template, i, open - i);
            var value = resolve(template.Substring(open + 1, close - open - 1));
            if (value is null)
            {
                return null;
            }

            _ = result.Append(value);
            i = close + 1;
        }

        return result.ToString();
    }
}
