namespace NetEvolve.ForgeCMS.Rendering;

/// <summary>What the page renderer renders. Created only from a route the index confirmed.</summary>
internal abstract record RenderTarget
{
    private protected RenderTarget() { }

    /// <summary>
    /// Gets the language of the address the target is served at (the configured tag), or <see langword="null"/> on a site
    /// without several languages. Menus, the language of the page and the cache identity follow it; the page cache key
    /// and the stored files carry it only when it is set, so single-language sites keep their keys.
    /// </summary>
    internal string? Language { get; init; }

    /// <summary>
    /// Gets the address the route index confirmed for the page view counters, exactly as the index returned it (a follow-up page
    /// folds into the address of its first page), or <see langword="null"/> when a view of the target is not counted.
    /// Never the request path.
    /// </summary>
    internal string? ViewAddress { get; init; }
}
