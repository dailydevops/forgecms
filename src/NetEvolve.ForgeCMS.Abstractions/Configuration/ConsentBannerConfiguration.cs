namespace NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>
/// The consent banner of the site (<c>consent:</c> in <c>forgecms.yaml</c>). The choice of a visitor is stored only in the
/// visitor's browser; the server never sees it.
/// </summary>
public sealed record ConsentBannerConfiguration
{
    /// <summary>The maximum length of <see cref="Title"/>.</summary>
    public const int MaxTitleLength = 100;

    /// <summary>The maximum length of <see cref="Text"/>.</summary>
    public const int MaxTextLength = 1000;

    /// <summary>The maximum length of each of the three labels.</summary>
    public const int MaxLabelLength = 50;

    /// <summary>The maximum length of <see cref="TextVersion"/>.</summary>
    public const int MaxVersionLength = 32;

    /// <summary>The validity in months used when none is configured.</summary>
    public const int DefaultValidityMonths = 6;

    /// <summary>Gets the title (heading) of the banner.</summary>
    public string Title { get; }

    /// <summary>Gets the text of the banner.</summary>
    public string Text { get; }

    /// <summary>Gets the label of the button that accepts.</summary>
    public string AcceptLabel { get; }

    /// <summary>Gets the label of the button that declines.</summary>
    public string DeclineLabel { get; }

    /// <summary>Gets the label of the footer button that reopens the banner.</summary>
    public string SettingsLabel { get; }

    /// <summary>Gets the version of the text; a changed version asks every visitor again.</summary>
    public string TextVersion { get; }

    /// <summary>Gets how many months a stored choice is valid, from 1 to 12.</summary>
    public int ValidityMonths { get; }

    /// <summary>
    /// Gets the texts per language tag (compared ignoring case), each entry a complete banner with the same version and validity.
    /// Empty for a banner with one text for every page; see <see cref="For"/>.
    /// </summary>
    public IReadOnlyDictionary<string, ConsentBannerConfiguration> Translations { get; init; } =
        new Dictionary<string, ConsentBannerConfiguration>();

    /// <summary>Gets the banner for a page language: the entry for the tag, else for its primary language, else this banner (the default language).</summary>
    /// <param name="language">The BCP 47 tag of the page, for example <c>de</c> or <c>en-US</c>.</param>
    /// <returns>The banner with the texts of the language; <see langword="this"/> when there is no translation for it.</returns>
    public ConsentBannerConfiguration For(string? language)
    {
        if (string.IsNullOrWhiteSpace(language) || Translations.Count == 0)
        {
            return this;
        }

        if (Translations.TryGetValue(language, out var exact))
        {
            return exact;
        }

        var dash = language.IndexOf('-', StringComparison.Ordinal);
        return dash > 0 && Translations.TryGetValue(language[..dash], out var primary) ? primary : this;
    }

    /// <summary>Initializes a new instance of the <see cref="ConsentBannerConfiguration"/> class.</summary>
    /// <param name="title">The title, 1 to <see cref="MaxTitleLength"/> characters.</param>
    /// <param name="text">The text, 1 to <see cref="MaxTextLength"/> characters.</param>
    /// <param name="acceptLabel">The accept label, 1 to <see cref="MaxLabelLength"/> characters.</param>
    /// <param name="declineLabel">The decline label, 1 to <see cref="MaxLabelLength"/> characters.</param>
    /// <param name="settingsLabel">The settings label, 1 to <see cref="MaxLabelLength"/> characters.</param>
    /// <param name="textVersion">The text version, 1 to <see cref="MaxVersionLength"/> characters.</param>
    /// <param name="validityMonths">The validity in months, 1 to 12.</param>
    /// <exception cref="ArgumentException">A text is empty, too long or contains a control character (the text also allows line breaks).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="validityMonths"/> is not between 1 and 12.</exception>
    public ConsentBannerConfiguration(
        string title,
        string text,
        string acceptLabel,
        string declineLabel,
        string settingsLabel,
        string textVersion = "1",
        int validityMonths = DefaultValidityMonths
    )
    {
        Title = Check(title, MaxTitleLength, false, nameof(title));
        Text = Check(text, MaxTextLength, true, nameof(text));
        AcceptLabel = Check(acceptLabel, MaxLabelLength, false, nameof(acceptLabel));
        DeclineLabel = Check(declineLabel, MaxLabelLength, false, nameof(declineLabel));
        SettingsLabel = Check(settingsLabel, MaxLabelLength, false, nameof(settingsLabel));
        TextVersion = Check(textVersion, MaxVersionLength, false, nameof(textVersion));
        ArgumentOutOfRangeException.ThrowIfLessThan(validityMonths, 1, nameof(validityMonths));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(validityMonths, 12, nameof(validityMonths));
        ValidityMonths = validityMonths;
    }

    private static string Check(string? value, int max, bool allowLineBreaks, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
        if (value.Length > max)
        {
            throw new ArgumentException($"'{name}' must have at most {max} characters.", name);
        }

        if (value.Any(c => char.IsControl(c) && !(allowLineBreaks && c is '\n' or '\r')))
        {
            throw new ArgumentException($"'{name}' must not contain control characters.", name);
        }

        return value;
    }
}
