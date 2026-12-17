namespace NetEvolve.ForgeCMS.Routing;

/// <summary>Nothing is served at the address: the not-found page. Unknown addresses, drafts and bad pages look the same.</summary>
internal sealed record Missing : RouteDecision
{
    internal static Missing Instance { get; } = new();
}
