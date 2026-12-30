namespace NetEvolve.ForgeCMS.Abstractions.Settings;

/// <summary>One editable field of a settings section.</summary>
/// <param name="Name">The property name; the key used when saving.</param>
/// <param name="Label">The display name (the <c>Display</c> attribute, else the property name).</param>
/// <param name="Kind">The kind of input.</param>
/// <param name="Value">The current value as invariant text; empty when unset.</param>
public sealed record SettingsField(string Name, string Label, SettingsFieldKind Kind, string Value);
