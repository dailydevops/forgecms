namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the links to the previous and next post. Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class PostNavigation : ForgeTemplate<PostNavigationModel>;
