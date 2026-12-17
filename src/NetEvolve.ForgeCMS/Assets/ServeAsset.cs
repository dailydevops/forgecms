namespace NetEvolve.ForgeCMS.Assets;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Routing;

/// <summary>Deliver a page-local file that the route index confirmed as published.</summary>
/// <param name="Path">The asset path from the route index, never built from the request.</param>
internal sealed record ServeAsset(AssetPath Path) : RouteDecision;
