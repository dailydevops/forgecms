namespace NetEvolve.ForgeCMS.ExternalLinks;

/// <summary>One external link of published content, as the internal link pass found it.</summary>
/// <param name="SourcePath">The content path of the page.</param>
/// <param name="Url">The target as written in Markdown.</param>
/// <param name="Line">The 1-based line in the content, or 0 when unknown.</param>
internal readonly record struct ExternalLinkOccurrence(string SourcePath, string Url, int Line);
