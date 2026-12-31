namespace NetEvolve.ForgeCMS.Abstractions.Placements;

/// <summary>
/// Implemented by a theme (next to <c>IForgeTheme</c>) to declare its placements; the host collects them from the registered theme.
/// </summary>
public interface IPlacementProvider
{
    /// <summary>Gets the placements the theme declares.</summary>
    /// <returns>The placements.</returns>
    IEnumerable<Placement> GetPlacements();
}
