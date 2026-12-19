namespace NetEvolve.ForgeCMS.Rendering;

using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>A published content page.</summary>
/// <param name="Route">The route the index resolved.</param>
/// <param name="IsStart">Whether the page is served at <c>/</c>.</param>
internal sealed record ContentTarget(PageRoute Route, bool IsStart) : RenderTarget
{
    /// <summary>Gets a value indicating whether the target is a draft shown to a permitted request. Such a target is never cached.</summary>
    internal bool IsPreview { get; init; }

    /// <summary>
    /// Gets a value indicating whether <see cref="Route"/> is a page of the default language served at the prefixed address of
    /// <see cref="RenderTarget.Language"/> because that language has no published translation. Its canonical address is the default one.
    /// </summary>
    internal bool IsFallback { get; init; }
}
