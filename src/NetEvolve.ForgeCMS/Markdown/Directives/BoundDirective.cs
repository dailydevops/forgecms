namespace NetEvolve.ForgeCMS.Markdown.Directives;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A placeholder resolved against the registry.</summary>
/// <param name="Slot">The directive slot type, for example <see cref="NoteDirective"/>; the template registry maps it to the theme component.</param>
/// <param name="Model">The bound model; its runtime type is the directive's model type.</param>
public sealed record BoundDirective(Type Slot, ForgeModel Model);
