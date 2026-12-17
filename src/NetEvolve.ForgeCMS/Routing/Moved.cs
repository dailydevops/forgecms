namespace NetEvolve.ForgeCMS.Routing;

/// <summary>A 301 redirect.</summary>
/// <param name="Location">A site-relative, percent-encoded path with exactly one leading <c>/</c>, plus the re-encoded query.</param>
internal sealed record Moved(string Location) : RouteDecision;
