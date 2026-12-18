namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>A default component a plugin supplies for a slot.</summary>
/// <param name="Slot">The slot type.</param>
/// <param name="Component">The component type.</param>
public sealed record ForgePluginTemplate(Type Slot, Type Component);
