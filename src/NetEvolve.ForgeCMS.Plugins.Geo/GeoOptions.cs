namespace NetEvolve.ForgeCMS.Plugins.Geo;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// The options of the GEO plugin, set by host code in <see cref="GeoExtensions.AddGeo"/> and registered as the typed site settings
/// section <c>geo</c> (the flat properties are editable in the admin; <see cref="DisallowedCrawlers"/> is a list and stays host code).
/// A value outside its range stops the start (<see cref="ArgumentException"/> from <c>AddGeo</c>).
/// </summary>
public sealed class GeoOptions
{
    /// <summary>The smallest <see cref="MaxItems"/>.</summary>
    public const int MinItemsLimit = 1;

    /// <summary>The largest <see cref="MaxItems"/>.</summary>
    public const int MaxItemsLimit = 1000;

    /// <summary>The longest <see cref="Description"/>.</summary>
    public const int MaxDescriptionLength = 500;

    /// <summary>The most entries of <see cref="DisallowedCrawlers"/>.</summary>
    public const int MaxDisallowedCrawlers = 20;

    /// <summary>Gets or sets the one-line description under the site name in <c>/llms.txt</c>. Empty (the default) writes none.</summary>
    [Display(Name = "Description")]
    [StringLength(MaxDescriptionLength)]
    public string? Description { get; set; }

    /// <summary>Gets or sets the most pages listed in <c>/llms.txt</c>, 1 to 1000. Default 200.</summary>
    [Display(Name = "Maximum pages")]
    [Range(MinItemsLimit, MaxItemsLimit)]
    public int MaxItems { get; set; } = 200;

    /// <summary>Gets or sets a value indicating whether a <c>&lt;link rel="alternate" type="text/plain"&gt;</c> to <c>/llms.txt</c> is written in the head. Default <see langword="true"/>.</summary>
    [Display(Name = "Link in head")]
    public bool HeadLink { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the plugin contributes the <c>robots.txt</c> groups of AI crawlers. Default <see langword="true"/>.</summary>
    [Display(Name = "robots.txt rules")]
    public bool Robots { get; set; } = true;

    /// <summary>
    /// Gets the crawlers that get <c>Disallow: /</c> instead of <c>Allow: /</c>, at most 20. The core checks the names and reports an
    /// invalid one as <c>RobotsRuleInvalid</c>.
    /// </summary>
    public IList<string> DisallowedCrawlers { get; } = [];

    internal GeoOptions Validated()
    {
        if (MaxItems is < MinItemsLimit or > MaxItemsLimit)
        {
            throw new ArgumentException($"MaxItems must be {MinItemsLimit} to {MaxItemsLimit}.", nameof(MaxItems));
        }

        if (Description is { Length: > MaxDescriptionLength })
        {
            throw new ArgumentException(
                $"Description has at most {MaxDescriptionLength} characters.",
                nameof(Description)
            );
        }

        if (DisallowedCrawlers.Count > MaxDisallowedCrawlers)
        {
            throw new ArgumentException(
                $"At most {MaxDisallowedCrawlers} DisallowedCrawlers entries are allowed.",
                nameof(DisallowedCrawlers)
            );
        }

        if (DisallowedCrawlers.Any(static c => c is null))
        {
            throw new ArgumentException("A DisallowedCrawlers entry is null.", nameof(DisallowedCrawlers));
        }

        var copy = new GeoOptions
        {
            Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
            MaxItems = MaxItems,
            HeadLink = HeadLink,
            Robots = Robots,
        };
        foreach (var crawler in DisallowedCrawlers)
        {
            copy.DisallowedCrawlers.Add(crawler);
        }

        return copy;
    }
}
