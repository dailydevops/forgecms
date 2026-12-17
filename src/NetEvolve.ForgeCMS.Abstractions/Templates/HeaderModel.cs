namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="Header"/>.</summary>
/// <param name="SiteTitle">The site title.</param>
/// <param name="Navigation">The navigation of the header, to be rendered with the <see cref="Abstractions.Templates.Navigation"/> slot.</param>
public sealed record HeaderModel(string SiteTitle, NavigationModel Navigation) : ForgeModel;
