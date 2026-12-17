namespace NetEvolve.ForgeCMS.Diagnostics;

/// <summary>The classification of a link target; <see cref="Path"/> is set for <see cref="LinkTargetKind.Internal"/>.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Path">The normalized request path: starts with <c>/</c>, no trailing slash (except the root), no query, no fragment.</param>
internal readonly record struct LinkTarget(LinkTargetKind Kind, string? Path = null);
