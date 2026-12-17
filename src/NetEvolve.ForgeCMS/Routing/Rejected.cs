namespace NetEvolve.ForgeCMS.Routing;

/// <summary>The path is invalid or reserved: a bare 404 without rendering and without index or cache access.</summary>
internal sealed record Rejected : RouteDecision
{
    internal static Rejected Instance { get; } = new();
}
