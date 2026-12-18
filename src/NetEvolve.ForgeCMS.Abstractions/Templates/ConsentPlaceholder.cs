namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the placeholder of a third-party embed that loads only after consent. Optional; a theme or the core may provide the component.</summary>
[OptionalSlot]
public abstract class ConsentPlaceholder : ForgeTemplate<ConsentPlaceholderModel>;
