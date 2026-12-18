namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the place below a post where a plugin shows comments; without a component there are no comments. Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class Comments : ForgeTemplate<CommentsModel>;
