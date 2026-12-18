namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: all terms of one kind (tag or category overview), not paged. Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class TermOverview : ForgeTemplate<TermOverviewModel>;
