namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the XML sitemap. Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class SitemapTemplate : ForgeTemplate<SitemapModel>;
