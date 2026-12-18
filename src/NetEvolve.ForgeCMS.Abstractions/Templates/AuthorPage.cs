namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the page of one author with the author's posts. Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class AuthorPage : ForgeTemplate<AuthorPageModel>;
