namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="Navigation"/>.</summary>
/// <param name="Items">The navigation entries.</param>
public sealed record NavigationModel(IReadOnlyList<NavigationItem> Items) : ForgeModel;
