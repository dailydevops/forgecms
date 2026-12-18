namespace NetEvolve.ForgeCMS.Abstractions.Diagnostics;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// Checks one draft before it is saved, with the same rules the site applies to stored content: internal links and
/// asset references in the Markdown (the rules of the background link pass) and the <c>permalink</c> (the rules of the
/// route index). The check has no side effect: nothing is stored, nothing is added to <see cref="IContentDiagnostics"/>,
/// and no request leaves the process; external links are only classified.
/// </summary>
/// <remarks>
/// <para>
/// Severity: an invalid or colliding permalink is reported as <see cref="ContentDiagnosticSeverity.Error"/> and should
/// block saving; broken links and asset references are <see cref="ContentDiagnosticSeverity.Warning"/>. A link to a
/// draft page is not reported as broken, as in the background pass.
/// </para>
/// <para>
/// Relative references resolve against the address the page has after saving, computed by
/// <see cref="NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex.GetProspectiveAddressAsync"/> from the path and
/// the draft permalink: for a new page as for a stored one, also when the draft changes the permalink. Besides the
/// permalink, the check reports as <see cref="ContentDiagnosticSeverity.Error"/> when the address the file would
/// have by its name alone (also when that is not a valid permalink form) or an address its page-local files would get
/// under the permalink is already claimed by another item (indexing would serve neither). Known limit: the check
/// runs against the current index. A link to a page or file that is created at the same moment counts as broken, and a
/// permalink is compared with the addresses indexed now. A path outside every collection, or an ignored file, has no
/// address: its relative references are not checked, absolute targets are.
/// </para>
/// <para>
/// The text is untrusted: the work is
/// bounded (body size, links per page), cancellation is honored and every text in an entry is cleaned. Malformed input
/// yields entries, not exceptions. Only hosts that use the ForgeCMS core have an implementation.
/// </para>
/// </remarks>
public interface IContentDraftCheck
{
    /// <summary>Checks a draft.</summary>
    /// <param name="path">The content path the draft is saved at; for a new item the path it will get.</param>
    /// <param name="markdown">The Markdown body of the draft.</param>
    /// <param name="permalink">The <c>permalink</c> of the draft, or <see langword="null"/> when it has none.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The entries; empty when nothing is wrong. Entry source path is <paramref name="path"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="markdown"/> is <see langword="null"/>.</exception>
    ValueTask<IReadOnlyList<ContentDiagnosticEntry>> CheckAsync(
        ContentPath path,
        string markdown,
        string? permalink,
        CancellationToken ct
    );

    /// <summary>
    /// Checks the <c>publishAt</c> of a draft with <see cref="PublishAtRules"/>. No side effect, as <see cref="CheckAsync"/>.
    /// </summary>
    /// <param name="path">The content path the draft is saved at.</param>
    /// <param name="publishAt">The <c>publishAt</c> of the draft, or <see langword="null"/> when it has none.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>One <see cref="ContentDiagnosticSeverity.Warning"/> entry <see cref="ContentDiagnosticCodes.InvalidPublishAt"/> when the value is not valid; empty otherwise.</returns>
    ValueTask<IReadOnlyList<ContentDiagnosticEntry>> CheckPublishAtAsync(
        ContentPath path,
        string? publishAt,
        CancellationToken cancellationToken
    );
}
