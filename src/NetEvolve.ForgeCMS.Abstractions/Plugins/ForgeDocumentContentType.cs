namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>The closed list of content types a plugin document may have. Every answer is UTF-8; <c>text/html</c> is not expressible.</summary>
public enum ForgeDocumentContentType
{
    /// <summary><c>application/xml</c> (for example a sitemap).</summary>
    Xml,

    /// <summary><c>application/atom+xml</c>.</summary>
    Atom,

    /// <summary><c>application/rss+xml</c>.</summary>
    Rss,

    /// <summary><c>text/plain</c> (for example <c>llms.txt</c>).</summary>
    Text,
}
