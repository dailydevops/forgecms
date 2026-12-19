namespace NetEvolve.ForgeCMS.Diagnostics;

using System.Globalization;
using System.Text;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Markdown;

/// <summary>
/// The rule set for the links of one Markdown document, shared by the background link pass and the draft check: the
/// body is cut at <see cref="ContentLinkChecker.MaxBodyLength"/>, at most <see cref="ContentLinkChecker.MaxLinksPerPage"/>
/// links are looked at (Markdown links and, when HTML is rendered, the references of raw HTML), external links are
/// skipped, and every internal target that does not resolve yields one entry. A body or link limit that is reached
/// yields one <see cref="ContentDiagnosticCodes.LinkCheckLimit"/> entry.
/// </summary>
internal static class DocumentLinkWalk
{
    private const string MediaPrefix = "/media/";

    // One pipeline per setting, built by the factory the renderer uses, so both see the same links.
    private static readonly MarkdownPipeline PipelineWithHtml = Pipeline(false);
    private static readonly MarkdownPipeline PipelineWithoutHtml = Pipeline(true);

    private static MarkdownPipeline Pipeline(bool disableHtml) =>
        MarkdownPipelines.CreateBuilder(disableHtml).UsePreciseSourceLocation().Build();

    // One reference to check: Kind is "link" or "image" for Markdown and the element name for raw HTML.
    private readonly record struct Reference(string Kind, string? Url, int Line, bool Html, bool Asset);

    /// <summary>Walks the Markdown AST once and reports every broken link and asset reference.</summary>
    /// <param name="resolver">Resolves targets against the route index and the asset store.</param>
    /// <param name="path">The content path of the document; its address resolves relative targets.</param>
    /// <param name="markdown">The Markdown text.</param>
    /// <param name="add">Receives each entry.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <param name="disableHtml">
    /// Whether the renderer shows raw HTML as text (<c>ForgeCmsOptions.DisableHtml</c>); raw HTML is only looked at when it is rendered.
    /// </param>
    /// <param name="external">
    /// Receives each external link (target and 1-based line, 0 when unknown); <see langword="null"/>: external links are skipped.
    /// </param>
    /// <param name="used">Receives the file of each link that resolves to an asset-store file or a page-local file; may repeat.</param>
    /// <param name="addressOf">
    /// Gets the address relative targets resolve against; asked for once, and only when a relative target occurs.
    /// <see langword="null"/>: the address the index serves the path at now.
    /// </param>
    internal static async Task RunAsync(
        LinkResolver resolver,
        ContentPath path,
        string markdown,
        Action<ContentDiagnosticEntry> add,
        CancellationToken ct,
        bool disableHtml = false,
        Func<CancellationToken, ValueTask<string?>>? addressOf = null,
        Action<string, int>? external = null,
        Action<AssetPath>? used = null
    )
    {
        ct.ThrowIfCancellationRequested();
        var cut = markdown.Length > ContentLinkChecker.MaxBodyLength;
        var body = cut ? markdown[..ContentLinkChecker.MaxBodyLength] : markdown;
        // One limit entry per document: the cut already says that links after it are not looked at. The limit entry
        // goes out first, before the (capped) entries of the broken references, so that no cap can drop it.
        var limit = cut ? "bodyCut" : null;
        var entries = new List<ContentDiagnosticEntry>();

        string? address = null;
        var addressKnown = false;
        var inPage = 0;
        var found = new List<RawHtmlReference>();
        var references = new List<Reference>();
        try
        {
            foreach (
                var node in Markdown.Parse(body, disableHtml ? PipelineWithoutHtml : PipelineWithHtml).Descendants()
            )
            {
                references.Clear();
                var tooMany = false;
                switch (node)
                {
                    case LinkInline link:
                        if (++inPage > ContentLinkChecker.MaxLinksPerPage)
                        {
                            tooMany = true;
                            break;
                        }

                        references.Add(new(link.IsImage ? "image" : "link", link.Url, link.Line, false, link.IsImage));
                        break;
                    case HtmlInline inline when !disableHtml:
                        found.Clear();
                        tooMany = RawHtmlScanner.Scan(inline.Tag, found, ContentLinkChecker.MaxLinksPerPage - inPage);
                        foreach (var html in found)
                        {
                            references.Add(Of(html, inline.Line));
                        }

                        inPage += references.Count;
                        break;
                    case HtmlBlock block when !disableHtml:
                        found.Clear();
                        var text = Text(block, out var rows);
                        tooMany = RawHtmlScanner.Scan(text, found, ContentLinkChecker.MaxLinksPerPage - inPage);
                        var row = 0;
                        var position = 0;
                        foreach (var html in found)
                        {
                            // The offsets only grow, so the lines are counted once over the text.
                            for (; position < html.Offset; position++)
                            {
                                row += text[position] == '\n' ? 1 : 0;
                            }

                            references.Add(Of(html, rows[Math.Min(row, rows.Length - 1)]));
                        }

                        inPage += references.Count;
                        break;
                    default:
                        continue;
                }

                foreach (var reference in references)
                {
                    await CheckAsync(reference).ConfigureAwait(false);
                }

                if (tooMany)
                {
                    limit ??= "linkLimit";
                    return;
                }
            }
        }
        finally
        {
            if (limit is not null)
            {
                add(LimitEntry(path.Value, limit));
            }

            foreach (var entry in entries)
            {
                add(entry);
            }
        }

        async ValueTask CheckAsync(Reference reference)
        {
            var target = LinkTargets.Classify(reference.Url, null);
            if (target.Kind == LinkTargetKind.Ignore && reference.Url is [not ('#' or '?'), ..])
            {
                // A relative target needs the address of the page; it is only asked for when one occurs.
                if (!addressKnown)
                {
                    address = addressOf is null
                        ? (await resolver.Index.GetAddressAsync(path, ct).ConfigureAwait(false))?.Address
                        : await addressOf(ct).ConfigureAwait(false);
                    addressKnown = true;
                }

                target = LinkTargets.Classify(reference.Url, address);
            }

            // Only Markdown links feed the external link check; external values of raw HTML are skipped.
            if (target.Kind == LinkTargetKind.External && reference.Url is not null && !reference.Html)
            {
                external?.Invoke(reference.Url, reference.Line >= 0 ? reference.Line + 1 : 0);
            }

            if (target.Kind is LinkTargetKind.Ignore or LinkTargetKind.External)
            {
                return;
            }

            if (target.Kind == LinkTargetKind.Internal)
            {
                var resolved = await resolver.ResolveTargetAsync(target.Path!, ct).ConfigureAwait(false);
                if (resolved.Exists)
                {
                    if (resolved.Asset.Value is not null)
                    {
                        used?.Invoke(resolved.Asset);
                    }

                    return;
                }
            }

            entries.Add(Entry(path.Value, reference, target));
        }
    }

    private static Reference Of(RawHtmlReference html, int line) =>
        new(html.Element, html.Value, line, true, html.Element is "img" or "source" or "video" or "audio");

    // The lines of an HTML block as one text, and the line of the document each row came from.
    private static string Text(HtmlBlock block, out int[] rows)
    {
        var lines = block.Lines;
        rows = new int[Math.Max(lines.Count, 1)];
        var text = new StringBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines.Lines[i];
            rows[i] = line.Line;
            _ = text.Append(line.Slice.AsSpan()).Append('\n');
        }

        return text.ToString();
    }

    private static ContentDiagnosticEntry LimitEntry(string path, string reason) =>
        new(
            ContentDiagnosticSeverity.Warning,
            ContentDiagnosticCodes.LinkCheckLimit,
            path,
            null,
            null,
            reason == "bodyCut"
                ? $"The page is longer than {ContentLinkChecker.MaxBodyLength} characters; the links after that are not checked."
                : $"The page has more than {ContentLinkChecker.MaxLinksPerPage} links and references; the rest are not checked."
        )
        {
            Arguments = ContentDiagnosticArguments.Of(("reason", reason)),
        };

    private static ContentDiagnosticEntry Entry(string path, Reference reference, LinkTarget target)
    {
        var asset = reference.Asset || target.Path?.StartsWith(MediaPrefix, StringComparison.Ordinal) == true;
        var shown = ContentDiagnosticText.Clean(reference.Url?.Length > 100 ? reference.Url[..100] : reference.Url);
        var what =
            reference.Html ? $"The '{reference.Kind}' element target"
            : reference.Asset ? "Image target"
            : "Link target";
        var reason =
            target.Kind == LinkTargetKind.Invalid
                ? "is not a valid internal target"
                : $"does not resolve to {(asset ? "an asset" : "a page")}";
        var position = reference.Line >= 0 ? $" (line {reference.Line + 1} of the content)" : string.Empty;
        return new(
            ContentDiagnosticSeverity.Warning,
            asset ? ContentDiagnosticCodes.BrokenAssetReference : ContentDiagnosticCodes.BrokenInternalLink,
            path,
            null,
            null,
            $"{what} '{shown}' {reason}{position}."
        )
        {
            Arguments =
                reference.Line >= 0
                    ? ContentDiagnosticArguments.Of(
                        ("kind", reference.Kind),
                        (
                            "reason",
                            target.Kind == LinkTargetKind.Invalid ? "invalidTarget"
                            : asset ? "noAsset"
                            : "noPage"
                        ),
                        ("target", shown),
                        ("line", (reference.Line + 1).ToString(CultureInfo.InvariantCulture))
                    )
                    : ContentDiagnosticArguments.Empty,
        };
    }
}
