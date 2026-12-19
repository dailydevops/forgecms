namespace NetEvolve.ForgeCMS.Authors;

using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Rendering;

/// <summary>The overview of all authors.</summary>
/// <param name="Route">The route the index resolved.</param>
internal sealed record AuthorOverviewTarget(AuthorOverviewRoute Route) : RenderTarget;
