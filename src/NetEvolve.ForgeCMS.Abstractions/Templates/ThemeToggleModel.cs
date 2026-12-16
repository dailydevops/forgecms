namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="ThemeToggle"/>.</summary>
/// <param name="SupportedColorModes">The color modes the active theme supports.</param>
public sealed record ThemeToggleModel(ColorModes SupportedColorModes) : ForgeModel;
