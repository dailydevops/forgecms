namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="Footer"/>.</summary>
/// <param name="SiteTitle">The site title.</param>
public sealed record FooterModel(string SiteTitle) : ForgeModel;
