namespace NetEvolve.ForgeCMS.Admin.Content;

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>Slug rules for new content: lowercase letters, digits and single hyphens.</summary>
internal static partial class ContentSlug
{
    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlugCharacters();

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex Valid();

    /// <summary>Proposes a slug from a title; empty when the title has no usable character.</summary>
    internal static string From(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (var c in title.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                _ = builder.Append(char.ToLowerInvariant(c));
            }
        }

        return NonSlugCharacters().Replace(builder.ToString(), "-").Trim('-');
    }

    internal static bool IsValid(string? slug) => slug is not null && Valid().IsMatch(slug);
}
