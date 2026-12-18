namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="LanguageSwitcher"/>.</summary>
/// <param name="Languages">The available languages.</param>
public sealed record LanguageSwitcherModel(IReadOnlyList<LanguageLink> Languages) : ForgeModel;
