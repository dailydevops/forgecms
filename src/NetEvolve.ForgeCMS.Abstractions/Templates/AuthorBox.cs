namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the authors of a post. Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class AuthorBox : ForgeTemplate<AuthorBoxModel>;
