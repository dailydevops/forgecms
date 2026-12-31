namespace NetEvolve.ForgeCMS.Plugins.Seo;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// The options of the SEO plugin, set by host code in <see cref="SeoExtensions.AddSeo"/> and registered as the typed site settings
/// section <c>seo</c> (the flat properties are editable in the admin; <see cref="RobotsDisallow"/> is a list and stays host code). A value outside its range stops the start
/// (<see cref="ArgumentException"/> from <c>AddSeo</c>); an unusable <see cref="DefaultImage"/> does not, it is reported as
/// <c>SeoImageInvalid</c> and left out.
/// </summary>
public sealed class SeoOptions
{
    /// <summary>The smallest <see cref="DescriptionMaxLength"/>.</summary>
    public const int MinDescriptionLength = 50;

    /// <summary>The largest <see cref="DescriptionMaxLength"/>.</summary>
    public const int MaxDescriptionLength = 300;

    /// <summary>The most entries of <see cref="RobotsDisallow"/>.</summary>
    public const int MaxRobotsDisallow = 20;

    /// <summary>Gets or sets a value indicating whether Open Graph and Twitter card tags are written. Default <see langword="true"/>.</summary>
    [Display(Name = "Open Graph and Twitter cards")]
    public bool OpenGraph { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether JSON-LD blocks are written. Default <see langword="true"/>.</summary>
    [Display(Name = "JSON-LD")]
    public bool JsonLd { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether feed discovery links are written. Default <see langword="true"/>.</summary>
    [Display(Name = "Feed links")]
    public bool FeedLinks { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the plugin contributes the <c>robots.txt</c> rules.
    /// The <c>noindex</c> meta tag for the search page, the not-found page and drafts is always written and not affected.
    /// Default <see langword="true"/>.
    /// </summary>
    [Display(Name = "robots.txt rules")]
    public bool Robots { get; set; } = true;

    /// <summary>
    /// Gets or sets the image of a page that has none: an absolute <c>http</c>/<c>https</c> address or a site-relative one like the front
    /// matter <c>image</c>. Empty (the default) means no fallback image.
    /// </summary>
    [Display(Name = "Default image")]
    public string? DefaultImage { get; set; }

    /// <summary>Gets or sets the length at which <c>og:description</c> is shortened at a word boundary, 50 to 300. Default 160.</summary>
    [Display(Name = "Description length")]
    [Range(MinDescriptionLength, MaxDescriptionLength)]
    public int DescriptionMaxLength { get; set; } = 160;

    /// <summary>
    /// Gets the paths added as <c>Disallow</c> rules for every crawler, at most 20. The core checks them and reports an invalid one as
    /// <c>RobotsRuleInvalid</c>.
    /// </summary>
    public IList<string> RobotsDisallow { get; } = [];

    internal SeoOptions Validated()
    {
        if (DescriptionMaxLength is < MinDescriptionLength or > MaxDescriptionLength)
        {
            throw new ArgumentException(
                $"DescriptionMaxLength must be {MinDescriptionLength} to {MaxDescriptionLength}.",
                nameof(DescriptionMaxLength)
            );
        }

        if (RobotsDisallow.Count > MaxRobotsDisallow)
        {
            throw new ArgumentException(
                $"At most {MaxRobotsDisallow} RobotsDisallow entries are allowed.",
                nameof(RobotsDisallow)
            );
        }

        if (RobotsDisallow.Any(static p => p is null))
        {
            throw new ArgumentException("A RobotsDisallow entry is null.", nameof(RobotsDisallow));
        }

        var copy = new SeoOptions
        {
            OpenGraph = OpenGraph,
            JsonLd = JsonLd,
            FeedLinks = FeedLinks,
            Robots = Robots,
            DefaultImage = string.IsNullOrWhiteSpace(DefaultImage) ? null : DefaultImage.Trim(),
            DescriptionMaxLength = DescriptionMaxLength,
        };
        foreach (var path in RobotsDisallow)
        {
            copy.RobotsDisallow.Add(path);
        }

        return copy;
    }
}
