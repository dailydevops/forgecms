namespace NetEvolve.ForgeCMS.Plugins.Comments.Giscus;

using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// The options of the giscus plugin, set by host code in <see cref="GiscusExtensions.AddGiscus"/> and registered as the typed site settings
/// section <c>giscus</c> (the flat text and boolean properties are editable in the admin; <see cref="PrivacyPolicyUrl"/> is not a flat type and stays host code). A missing or invalid value stops the
/// start (<see cref="ArgumentException"/> from <c>AddGiscus</c>).
/// </summary>
public sealed partial class GiscusOptions
{
    /// <summary>The privacy policy shown when <see cref="PrivacyPolicyUrl"/> is not set.</summary>
    public const string DefaultPrivacyPolicyUrl =
        "https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement";

    private const string RepoRegex = "^[A-Za-z0-9_.-]{1,100}/[A-Za-z0-9_.-]{1,100}\\z";
    private const string ThemeRegex = "^[A-Za-z0-9_]{1,48}\\z";

    private static readonly string[] Mappings = ["pathname", "url", "title", "og:title"];

    /// <summary>Gets or sets the repository as <c>owner/name</c>. Required.</summary>
    [Display(Name = "Repository")]
    [MinLength(1)]
    [MaxLength(ConsentPlaceholderModel.MaxSettingValueLength)]
    [RegularExpression(RepoRegex, ErrorMessage = "Repo must be 'owner/name'.")]
    public string? Repo { get; set; }

    /// <summary>Gets or sets the repository id from the giscus configuration. Required.</summary>
    [Display(Name = "Repository id")]
    [MinLength(1)]
    [MaxLength(ConsentPlaceholderModel.MaxSettingValueLength)]
    public string? RepoId { get; set; }

    /// <summary>Gets or sets the discussion category name. Required.</summary>
    [Display(Name = "Category")]
    [MinLength(1)]
    [MaxLength(ConsentPlaceholderModel.MaxSettingValueLength)]
    public string? Category { get; set; }

    /// <summary>Gets or sets the discussion category id from the giscus configuration. Required.</summary>
    [Display(Name = "Category id")]
    [MinLength(1)]
    [MaxLength(ConsentPlaceholderModel.MaxSettingValueLength)]
    public string? CategoryId { get; set; }

    /// <summary>Gets or sets how a page maps to a discussion: <c>pathname</c> (default), <c>url</c>, <c>title</c> or <c>og:title</c>.</summary>
    [Display(Name = "Mapping")]
    [AllowedValues("pathname", "url", "title", "og:title")]
    public string Mapping { get; set; } = "pathname";

    /// <summary>Gets or sets a value indicating whether reactions are enabled. Default <see langword="true"/>.</summary>
    [Display(Name = "Reactions")]
    public bool ReactionsEnabled { get; set; } = true;

    /// <summary>Gets or sets the place of the comment box: <c>bottom</c> (default) or <c>top</c>.</summary>
    [Display(Name = "Comment box position")]
    [AllowedValues("top", "bottom")]
    public string InputPosition { get; set; } = "bottom";

    /// <summary>Gets or sets the name of a giscus theme (letters, digits, underscore). Default <c>preferred_color_scheme</c>.</summary>
    [Display(Name = "Theme")]
    [RegularExpression(ThemeRegex, ErrorMessage = "Theme must be a giscus theme name (letters, digits, underscore).")]
    public string Theme { get; set; } = "preferred_color_scheme";

    /// <summary>Gets or sets the absolute <c>http</c>/<c>https</c> address of the privacy policy. Default: <see cref="DefaultPrivacyPolicyUrl"/>.</summary>
    public Uri PrivacyPolicyUrl { get; set; } = new(DefaultPrivacyPolicyUrl);

    internal GiscusOptions Validated()
    {
        var repo = Required(Repo, nameof(Repo));
        if (!RepoPattern().IsMatch(repo))
        {
            throw new ArgumentException("Repo must be 'owner/name'.", nameof(Repo));
        }

        if (!Mappings.Contains(Mapping))
        {
            throw new ArgumentException($"Mapping must be one of: {string.Join(", ", Mappings)}.", nameof(Mapping));
        }

        if (InputPosition is not ("top" or "bottom"))
        {
            throw new ArgumentException("InputPosition must be 'top' or 'bottom'.", nameof(InputPosition));
        }

        if (Theme is null || !ThemePattern().IsMatch(Theme))
        {
            throw new ArgumentException(
                "Theme must be a giscus theme name (letters, digits, underscore).",
                nameof(Theme)
            );
        }

        if (PrivacyPolicyUrl is not { IsAbsoluteUri: true, Scheme: "http" or "https" })
        {
            throw new ArgumentException(
                "PrivacyPolicyUrl must be an absolute http or https address.",
                nameof(PrivacyPolicyUrl)
            );
        }

        return new GiscusOptions
        {
            Repo = repo,
            RepoId = Required(RepoId, nameof(RepoId)),
            Category = Required(Category, nameof(Category)),
            CategoryId = Required(CategoryId, nameof(CategoryId)),
            Mapping = Mapping,
            ReactionsEnabled = ReactionsEnabled,
            InputPosition = InputPosition,
            Theme = Theme,
            PrivacyPolicyUrl = PrivacyPolicyUrl,
        };
    }

    private static string Required(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"{name} is required.", name);
        }

        var trimmed = value.Trim();
        return trimmed.Length <= ConsentPlaceholderModel.MaxSettingValueLength
            ? trimmed
            : throw new ArgumentException(
                $"{name} is longer than {ConsentPlaceholderModel.MaxSettingValueLength} characters.",
                name
            );
    }

    [GeneratedRegex(RepoRegex, RegexOptions.CultureInvariant)]
    private static partial Regex RepoPattern();

    [GeneratedRegex(ThemeRegex, RegexOptions.CultureInvariant)]
    private static partial Regex ThemePattern();
}
