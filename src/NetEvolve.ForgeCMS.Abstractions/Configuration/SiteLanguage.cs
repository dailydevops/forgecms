namespace NetEvolve.ForgeCMS.Abstractions.Configuration;

using System.Globalization;
using System.Text.RegularExpressions;

/// <summary>One content language of the site, from <c>site.languages</c> in <c>forgecms.yaml</c>.</summary>
public sealed partial record SiteLanguage
{
    /// <summary>The maximum length of <see cref="Name"/>.</summary>
    public const int MaxNameLength = 100;

    // Strict language[-script][-region] instead of CultureInfo: CultureInfo accepts arbitrary text on Linux (ICU),
    // while the value ends up in <html lang>, in file names and in addresses.
    [GeneratedRegex("^[A-Za-z]{2,3}(-[A-Za-z]{4})?(-([A-Za-z]{2}|[0-9]{3}))?\\z", RegexOptions.CultureInvariant)]
    private static partial Regex LanguageTag();

    /// <summary>Gets the language tag as written, for example <c>de</c> or <c>en-US</c>. It names the language everywhere (<c>lang</c>, <c>hreflang</c>, the <c>language</c> arguments of the index).</summary>
    public string Tag { get; }

    /// <summary>Gets the address prefix and the file marker: <see cref="Tag"/> in lower case (<c>de</c>, <c>en-us</c>). Unique in the site.</summary>
    public string Prefix { get; }

    /// <summary>Gets the visible name of the language, for example for the language switcher; the tag when none is given.</summary>
    public string Name { get; }

    /// <summary>Initializes a new instance of the <see cref="SiteLanguage"/> class.</summary>
    /// <param name="tag">The language tag.</param>
    /// <param name="name">The visible name, or <see langword="null"/> for the tag.</param>
    /// <exception cref="ArgumentException">The tag is not a valid language tag, or the name is empty, longer than <see cref="MaxNameLength"/> or contains a control character.</exception>
    public SiteLanguage(string tag, string? name = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        if (!IsValidTag(tag))
        {
            throw new ArgumentException($"'{tag}' is not a valid language tag.", nameof(tag));
        }

        if (name is not null && (name.Trim().Length == 0 || name.Length > MaxNameLength || name.Any(char.IsControl)))
        {
            throw new ArgumentException(
                $"The language name must have 1 to {MaxNameLength} characters and no control character.",
                nameof(name)
            );
        }

        Tag = tag;
        Prefix = CultureInfo.InvariantCulture.TextInfo.ToLower(tag);
        Name = name ?? tag;
    }

    /// <summary>Checks the strict form <c>language[-script][-region]</c> (for example <c>de</c>, <c>en-US</c>).</summary>
    /// <param name="tag">The text to check.</param>
    /// <returns><see langword="true"/> for a valid tag.</returns>
    public static bool IsValidTag(string? tag) => tag is not null && LanguageTag().IsMatch(tag);
}
