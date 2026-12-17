namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="Sidebar"/>.</summary>
/// <param name="Navigation">The navigation of the sidebar, to be rendered with the <see cref="Abstractions.Templates.Navigation"/> slot.</param>
public sealed record SidebarModel(NavigationModel Navigation) : ForgeModel;
