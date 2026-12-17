namespace NetEvolve.ForgeCMS.Rendering;

using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>A published content page.</summary>
/// <param name="Route">The route the index resolved.</param>
/// <param name="IsStart">Whether the page is served at <c>/</c>.</param>
internal sealed record ContentTarget(PageRoute Route, bool IsStart) : RenderTarget
{
    /// <summary>Gets a value indicating whether the target is a draft shown to a permitted request. Such a target is never cached.</summary>
    internal bool IsPreview { get; init; }
}
