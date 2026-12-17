namespace NetEvolve.ForgeCMS.Theming;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>The registered theme. Startup validation requires exactly one.</summary>
public sealed class ForgeThemeOptions
{
    /// <summary>Gets the registered themes.</summary>
    public IList<IForgeTheme> Themes { get; } = [];

    /// <summary>Gets the color modes of the theme, or <see cref="ColorModes.None"/> when no theme is registered.</summary>
    public ColorModes SupportedColorModes => Themes.Count == 1 ? Themes[0].SupportedColorModes : ColorModes.None;

    /// <summary>Gets the URL path prefix under which the theme's Razor Class Library serves its static assets, or <see langword="null"/> when no theme is registered.</summary>
    public string? AssetBasePath =>
        Themes.Count == 1 ? $"/_content/{Themes[0].GetType().Assembly.GetName().Name}" : null;
}
