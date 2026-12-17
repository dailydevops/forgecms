namespace NetEvolve.ForgeCMS.Preview;

using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// The index reported a draft. <paramref name="Inner"/> is what the request would get if it may preview; without the
/// permission the answer is the plain not-found page, exactly as for an unknown address.
/// </summary>
/// <param name="Inner">The decision for a permitted request: a page, a page-local file or a redirect.</param>
internal sealed record Draft(RouteDecision Inner) : RouteDecision;
