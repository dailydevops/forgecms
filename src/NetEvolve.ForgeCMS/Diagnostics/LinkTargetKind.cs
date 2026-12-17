namespace NetEvolve.ForgeCMS.Diagnostics;

/// <summary>What a Markdown link target is, decided from its text alone.</summary>
internal enum LinkTargetKind
{
    /// <summary>Nothing to check: empty, a fragment of the same page, or a relative target of a page without an address.</summary>
    Ignore,

    /// <summary>Points outside the site (<c>http</c>, <c>mailto</c>, <c>//host</c>, any scheme); never requested.</summary>
    External,

    /// <summary>Malformed or unsafe: control characters, backslash, bad or encoded dot segments, escapes the site root.</summary>
    Invalid,

    /// <summary>A site-internal request path.</summary>
    Internal,
}
