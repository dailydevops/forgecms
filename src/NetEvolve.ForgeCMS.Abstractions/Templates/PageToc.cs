namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the table of contents of a page or post. Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class PageToc : ForgeTemplate<PageTocModel>;
