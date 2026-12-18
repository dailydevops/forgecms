namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="SitemapTemplate"/>.</summary>
/// <param name="Entries">The sitemap entries.</param>
public sealed record SitemapModel(IReadOnlyList<SitemapEntry> Entries) : ForgeModel;
