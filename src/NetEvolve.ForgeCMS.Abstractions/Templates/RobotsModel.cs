namespace NetEvolve.ForgeCMS.Abstractions.Templates;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>
/// Model of <see cref="RobotsTemplate"/>. The core has validated, merged and limited everything in it; a component writes only
/// what the model holds and adds no raw lines.
/// </summary>
/// <param name="Groups">The merged groups: one per user agent, rules without duplicates, in output order.</param>
/// <param name="SitemapUrl">The absolute address of the sitemap, or <see langword="null"/> when there is none.</param>
public sealed record RobotsModel(IReadOnlyList<RobotsGroup> Groups, Uri? SitemapUrl) : ForgeModel;
