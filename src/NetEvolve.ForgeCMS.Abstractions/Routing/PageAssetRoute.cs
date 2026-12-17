namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>A non-Markdown file beside an <c>index.md</c>, served under the URL of the page.</summary>
/// <param name="Path">The path of the file relative to the content root.</param>
/// <param name="IsDraft">
/// Whether the page beside the asset is a draft. The caller answers 404 for such an asset unless it shows drafts.
/// </param>
public sealed record PageAssetRoute(AssetPath Path, bool IsDraft) : RouteResolution;
