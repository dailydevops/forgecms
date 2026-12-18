namespace NetEvolve.ForgeCMS.Templates;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// Collects template registrations in four layers that are applied in a fixed order, the later layer winning:
/// core defaults, theme, plugins (sorted by name), host. The order of the calls on the builder does not matter.
/// </summary>
public sealed class ForgeTemplateOptions
{
    /// <summary>Gets the host layer: the <c>ReplaceTemplate</c> registrations, applied last and in call order, so the last registration for a slot wins.</summary>
    public IList<Action<IForgeTemplateRegistry>> Registrations { get; } = [];

    // The layer of the components the core itself supplies for optional slots. A core feature adds its default here
    // and needs no guard to stay below the theme.
    internal IList<Action<IForgeTemplateRegistry>> CoreDefaults { get; } = [];

    internal IList<Action<IForgeTemplateRegistry>> ThemeRegistrations { get; } = [];
}
