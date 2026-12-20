namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: all authors with a profile, not paged. Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class AuthorOverview : ForgeTemplate<AuthorOverviewModel>;
