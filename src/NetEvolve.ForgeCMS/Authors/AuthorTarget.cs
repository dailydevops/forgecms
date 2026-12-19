namespace NetEvolve.ForgeCMS.Authors;

using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Rendering;

/// <summary>One page of an author page (the profile and the items that name the author).</summary>
/// <param name="Route">The route the index resolved.</param>
/// <param name="Page">The validated page number, starting at 1.</param>
internal sealed record AuthorTarget(AuthorRoute Route, int Page) : RenderTarget;
