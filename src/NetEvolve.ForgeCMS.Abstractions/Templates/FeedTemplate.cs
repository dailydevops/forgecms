namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: an Atom or RSS feed; the model says which. Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class FeedTemplate : ForgeTemplate<FeedModel>;
