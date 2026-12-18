namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: additions to the document head (canonical address, description, alternates, feeds, breadcrumbs). Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class Head : ForgeTemplate<HeadModel>;
