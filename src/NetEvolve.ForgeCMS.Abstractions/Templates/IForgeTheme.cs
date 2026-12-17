namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A theme: a bundle of template registrations.</summary>
public interface IForgeTheme
{
    /// <summary>Gets the color modes the theme supports.</summary>
    ColorModes SupportedColorModes { get; }

    /// <summary>Registers the theme's components, one <see cref="IForgeTemplateRegistry.Use{TSlot, TComponent}"/> call per slot.</summary>
    /// <param name="templates">The registry to fill.</param>
    void Configure(IForgeTemplateRegistry templates);
}
