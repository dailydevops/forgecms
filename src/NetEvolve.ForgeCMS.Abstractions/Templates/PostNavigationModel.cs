namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="PostNavigation"/>.</summary>
/// <param name="Previous">The previous post, or <see langword="null"/>.</param>
/// <param name="Next">The next post, or <see langword="null"/>.</param>
public sealed record PostNavigationModel(NavigationItem? Previous, NavigationItem? Next) : ForgeModel;
