namespace NetEvolve.ForgeCMS.Documents;

/// <summary>The closed list of content types a document may have. Every answer is UTF-8.</summary>
internal enum DocumentContentType
{
    /// <summary><c>application/xml</c> (for example a sitemap).</summary>
    Xml,

    /// <summary><c>application/atom+xml</c>.</summary>
    Atom,

    /// <summary><c>application/rss+xml</c>.</summary>
    Rss,

    /// <summary><c>text/plain</c> (for example <c>robots.txt</c>).</summary>
    Text,
}
