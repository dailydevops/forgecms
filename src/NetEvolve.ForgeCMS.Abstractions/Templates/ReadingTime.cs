namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the estimated reading time of a post. Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class ReadingTime : ForgeTemplate<ReadingTimeModel>;
