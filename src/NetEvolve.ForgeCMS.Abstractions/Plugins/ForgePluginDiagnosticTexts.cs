namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>The codes of one plugin whose texts live in the resources of <see cref="Resources"/> (neutral English plus one file per language).</summary>
/// <param name="Resources">The resource marker type; its resx has the key <c>Diag.{Code}</c> for every code.</param>
/// <param name="Codes">The codes with their argument names.</param>
public sealed record ForgePluginDiagnosticTexts(Type Resources, IReadOnlyList<ForgePluginDiagnosticCode> Codes);
