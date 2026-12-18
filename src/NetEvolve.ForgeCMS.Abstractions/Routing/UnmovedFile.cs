namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>
/// A page-local file that would not follow the permalink of its page, as reported by
/// <see cref="IContentRouteIndex.GetProspectiveUnmovedFilesAsync"/>.
/// </summary>
/// <param name="FileName">
/// The file name as it is stored. It comes from the file system and is untrusted: it may contain control characters or
/// markup-like text and must be cleaned by the caller before it is stored or logged.
/// </param>
/// <param name="Reason">
/// A short reason, plain text, why the moved address of the file is not a valid address. It is derived from the
/// file name and must be cleaned by the caller before it is stored or logged.
/// </param>
public sealed record UnmovedFile(string FileName, string Reason)
{
    /// <summary>
    /// A stable key of <see cref="Reason"/> (the reason keys of the diagnostics documentation, for example
    /// <c>reserved</c> or <c>dotSegment</c>), so that a consumer can show the reason localized; <see langword="null"/>
    /// when the index gives none. Unknown keys must be treated as no key.
    /// </summary>
    public string? ReasonCode { get; init; }
}
