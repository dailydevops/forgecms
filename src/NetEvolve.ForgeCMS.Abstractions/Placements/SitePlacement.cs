namespace NetEvolve.ForgeCMS.Abstractions.Placements;

/// <summary>A placement the site added (see <see cref="PlacementBuilderExtensions.AddPlacement"/>).</summary>
/// <param name="Placement">The placement.</param>
public sealed record SitePlacement(Placement Placement);
