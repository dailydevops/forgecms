namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the other posts of the series a post belongs to. Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class SeriesNavigation : ForgeTemplate<SeriesNavigationModel>;
