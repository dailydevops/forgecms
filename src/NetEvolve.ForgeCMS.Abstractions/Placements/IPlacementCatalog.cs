namespace NetEvolve.ForgeCMS.Abstractions.Placements;

using System.Diagnostics.CodeAnalysis;

/// <summary>The read-only set of all placements: the theme's, plus those the site added (a site placement wins on a name conflict).</summary>
public interface IPlacementCatalog
{
    /// <summary>Gets all placements ordered by name.</summary>
    IReadOnlyList<Placement> All { get; }

    /// <summary>Resolves a placement by name (ordinal).</summary>
    /// <param name="name">The name.</param>
    /// <param name="placement">The placement when found.</param>
    /// <returns><see langword="true"/> when the placement exists.</returns>
    bool TryGet(string name, [NotNullWhen(true)] out Placement? placement);
}
