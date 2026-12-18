namespace NetEvolve.ForgeCMS.Diagnostics;

using System.Globalization;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>
/// The rule set for the links of one Markdown document, shared by the background link pass and the draft check: the
/// body is cut at <see cref="ContentLinkChecker.MaxBodyLength"/>, at most <see cref="ContentLinkChecker.MaxLinksPerPage"/>
/// links are looked at, external links are skipped, and every internal target that does not resolve yields one entry.
/// </summary>
internal static class DocumentLinkWalk
{
    private const string MediaPrefix = "/media/";
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePreciseSourceLocation()
        .Build();

    /// <summary>Walks the Markdown AST once and reports every broken link and asset reference.</summary>
    /// <param name="resolver">Resolves targets against the route index and the asset store.</param>
    /// <param name="path">The content path of the document; its address resolves relative targets.</param>
    /// <param name="markdown">The Markdown text.</param>
    /// <param name="add">Receives each entry.</param>
    /// <param name="ct">The cancellation token.</param>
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
        Func<CancellationToken, ValueTask<string?>>? addressOf = null,
        Action<string, int>? external = null,
        Action<AssetPath>? used = null
    )
    {
        ct.ThrowIfCancellationRequested();
        var body =
            markdown.Length > ContentLinkChecker.MaxBodyLength
                ? markdown[..ContentLinkChecker.MaxBodyLength]
                : markdown;
        string? address = null;
        var addressKnown = false;
        var inPage = 0;
        foreach (var link in Markdown.Parse(body, Pipeline).Descendants<LinkInline>())
        {
            if (++inPage > ContentLinkChecker.MaxLinksPerPage)
            {
                break;
            }

            var target = LinkTargets.Classify(link.Url, null);
            if (target.Kind == LinkTargetKind.Ignore && link.Url is [not ('#' or '?'), ..])
            {
                // A relative target needs the address of the page; it is only asked for when one occurs.
                if (!addressKnown)
                {
                    address = addressOf is null
                        ? (await resolver.Index.GetAddressAsync(path, ct).ConfigureAwait(false))?.Address
                        : await addressOf(ct).ConfigureAwait(false);
                    addressKnown = true;
                }

                target = LinkTargets.Classify(link.Url, address);
            }

            if (target.Kind == LinkTargetKind.External && link.Url is not null)
            {
                external?.Invoke(link.Url, link.Line >= 0 ? link.Line + 1 : 0);
            }

            if (target.Kind is LinkTargetKind.Ignore or LinkTargetKind.External)
            {
                continue;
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

                    continue;
                }
            }

            add(Entry(path.Value, link, target));
        }
    }

    private static ContentDiagnosticEntry Entry(string path, LinkInline link, LinkTarget target)
    {
        var asset = link.IsImage || target.Path?.StartsWith(MediaPrefix, StringComparison.Ordinal) == true;
        var shown = ContentDiagnosticText.Clean(link.Url?.Length > 100 ? link.Url[..100] : link.Url);
        var what = link.IsImage ? "Image" : "Link";
        var reason =
            target.Kind == LinkTargetKind.Invalid
                ? "is not a valid internal target"
                : $"does not resolve to {(asset ? "an asset" : "a page")}";
        var position = link.Line >= 0 ? $" (line {link.Line + 1} of the content)" : string.Empty;
        return new(
            ContentDiagnosticSeverity.Warning,
            asset ? ContentDiagnosticCodes.BrokenAssetReference : ContentDiagnosticCodes.BrokenInternalLink,
            path,
            null,
            null,
            $"{what} target '{shown}' {reason}{position}."
        )
        {
            Arguments =
                link.Line >= 0
                    ? ContentDiagnosticArguments.Of(
                        ("kind", link.IsImage ? "image" : "link"),
                        (
                            "reason",
                            target.Kind == LinkTargetKind.Invalid ? "invalidTarget"
                            : asset ? "noAsset"
                            : "noPage"
                        ),
                        ("target", shown),
                        ("line", (link.Line + 1).ToString(CultureInfo.InvariantCulture))
                    )
                    : ContentDiagnosticArguments.Empty,
        };
    }
}
