namespace NetEvolve.ForgeCMS.Rendering;

using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>One page of a section overview.</summary>
/// <param name="Route">The route the index resolved.</param>
/// <param name="Address">The address the index resolved to <paramref name="Route"/>; paging addresses are built from it.</param>
/// <param name="Page">The validated page number, starting at 1.</param>
/// <param name="IsStart">Whether the overview is served at <c>/</c>.</param>
internal sealed record OverviewTarget(SectionOverviewRoute Route, string Address, int Page, bool IsStart)
    : RenderTarget;
