namespace NetEvolve.ForgeCMS.Rendering;

using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>One page of a term page (the items of a tag or category).</summary>
/// <param name="Route">The route the index resolved.</param>
/// <param name="Page">The validated page number, starting at 1.</param>
internal sealed record TermTarget(TermRoute Route, int Page) : RenderTarget;
