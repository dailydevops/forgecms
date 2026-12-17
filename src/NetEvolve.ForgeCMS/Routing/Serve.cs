namespace NetEvolve.ForgeCMS.Routing;

using NetEvolve.ForgeCMS.Rendering;

/// <summary>Render and answer 200.</summary>
/// <param name="Target">What to render.</param>
internal sealed record Serve(RenderTarget Target) : RouteDecision;
