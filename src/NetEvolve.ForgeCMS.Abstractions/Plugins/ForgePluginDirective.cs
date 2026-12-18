namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>A directive a plugin registers.</summary>
/// <param name="Name">The directive name.</param>
/// <param name="Slot">The directive slot class.</param>
public sealed record ForgePluginDirective(string Name, Type Slot);
