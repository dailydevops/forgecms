namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the links to other languages of the current page. Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class LanguageSwitcher : ForgeTemplate<LanguageSwitcherModel>;
