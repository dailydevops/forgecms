namespace NetEvolve.ForgeCMS.Placements;

using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Theming;

internal sealed partial class PlacementCatalog : IPlacementCatalog
{
    private readonly Dictionary<string, Placement> _byName = new(StringComparer.Ordinal);

    public PlacementCatalog(
        IOptions<ForgeThemeOptions> themes,
        IEnumerable<SitePlacement> site,
        ILogger<PlacementCatalog> logger
    )
    {
        ArgumentNullException.ThrowIfNull(themes);
        ArgumentNullException.ThrowIfNull(site);
        ArgumentNullException.ThrowIfNull(logger);

        foreach (var provider in themes.Value.Themes.OfType<IPlacementProvider>())
        {
            foreach (var placement in provider.GetPlacements())
            {
                _byName[placement.Name] = placement;
            }
        }

        var themeNames = _byName.Keys.ToHashSet(StringComparer.Ordinal);
        foreach (var added in site)
        {
            if (themeNames.Contains(added.Placement.Name))
            {
                LogOverride(logger, added.Placement.Name);
                _ = themeNames.Remove(added.Placement.Name); // once per name
            }

            _byName[added.Placement.Name] = added.Placement;
        }

        All = [.. _byName.Values.OrderBy(p => p.Name, StringComparer.Ordinal)];
    }

    public IReadOnlyList<Placement> All { get; }

    public bool TryGet(string name, [NotNullWhen(true)] out Placement? placement)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _byName.TryGetValue(name, out placement);
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The site placement '{Name}' overrides the placement of the theme with the same name."
    )]
    private static partial void LogOverride(ILogger logger, string name);
}
