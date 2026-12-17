namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>Nothing serves the request path.</summary>
public sealed record RouteNotFound : RouteResolution
{
    /// <summary>Gets the shared instance.</summary>
    public static RouteNotFound Instance { get; } = new();
}
