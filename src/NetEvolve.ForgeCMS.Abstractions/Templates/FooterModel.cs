namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="Footer"/>.</summary>
/// <param name="SiteTitle">The site title.</param>
/// <param name="Navigation">The navigation of the footer, to be rendered with the <see cref="Abstractions.Templates.Navigation"/> slot.</param>
public sealed record FooterModel(string SiteTitle, NavigationModel Navigation) : ForgeModel;
