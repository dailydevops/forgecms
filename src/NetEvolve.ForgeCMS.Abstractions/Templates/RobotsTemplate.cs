namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the <c>/robots.txt</c> document. Optional; the core provides a default component.</summary>
[OptionalSlot]
public abstract class RobotsTemplate : ForgeTemplate<RobotsModel>;
