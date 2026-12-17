namespace NetEvolve.ForgeCMS.Rendering;

using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>A published content page.</summary>
/// <param name="Route">The route the index resolved.</param>
/// <param name="IsStart">Whether the page is served at <c>/</c>.</param>
internal sealed record ContentTarget(PageRoute Route, bool IsStart) : RenderTarget;
