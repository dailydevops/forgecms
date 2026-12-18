namespace NetEvolve.ForgeCMS.Rendering;

using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>The overview of all tags or all categories.</summary>
/// <param name="Route">The route the index resolved.</param>
internal sealed record TermOverviewTarget(TermOverviewRoute Route) : RenderTarget;
