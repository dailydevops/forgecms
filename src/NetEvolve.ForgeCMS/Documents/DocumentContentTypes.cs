namespace NetEvolve.ForgeCMS.Documents;

internal static class DocumentContentTypes
{
    /// <summary>Gets the <c>Content-Type</c> header value, always with <c>charset=utf-8</c>.</summary>
    internal static string Header(this DocumentContentType type) =>
        type switch
        {
            DocumentContentType.Xml => "application/xml; charset=utf-8",
            DocumentContentType.Atom => "application/atom+xml; charset=utf-8",
            DocumentContentType.Rss => "application/rss+xml; charset=utf-8",
            DocumentContentType.Text => "text/plain; charset=utf-8",
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };
}
