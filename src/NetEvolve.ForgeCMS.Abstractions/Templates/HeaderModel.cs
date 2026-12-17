namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="Header"/>.</summary>
/// <param name="SiteTitle">The site title.</param>
public sealed record HeaderModel(string SiteTitle) : ForgeModel;
