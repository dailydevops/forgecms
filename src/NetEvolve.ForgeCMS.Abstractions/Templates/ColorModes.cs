namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Color modes a theme supports.</summary>
[Flags]
public enum ColorModes
{
    /// <summary>No color mode.</summary>
    None = 0,

    /// <summary>Light mode.</summary>
    Light = 1,

    /// <summary>Dark mode.</summary>
    Dark = 2,

    /// <summary>Light and dark mode.</summary>
    Both = Light | Dark,
}
