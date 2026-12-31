namespace NetEvolve.ForgeCMS.Translation.Azure;

using System.Text.RegularExpressions;

/// <summary>Maps BCP 47 tags to the language codes of the Translator API.</summary>
internal static partial class AzureLanguages
{
    [GeneratedRegex(@"^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Tag();

    /// <summary>
    /// Translator codes are the primary subtag, except the variants it lists separately: <c>zh-Hans</c>, <c>zh-Hant</c>, <c>pt-pt</c> and
    /// <c>fr-ca</c>; <c>pt-BR</c> is <c>pt</c>, other regions are dropped.
    /// </summary>
    internal static bool TryMap(string? tag, out string code)
    {
        code = string.Empty;
        if (tag is null || !Tag().IsMatch(tag))
        {
            return false;
        }

        var parts = tag.ToUpperInvariant().Split('-');
        code = parts[0] switch
        {
            "ZH" => parts.Skip(1).Any(p => p is "HANT" or "TW" or "HK" or "MO") ? "zh-Hant" : "zh-Hans",
            "PT" when parts.Skip(1).Contains("PT") => "pt-pt",
            "FR" when parts.Skip(1).Contains("CA") => "fr-ca",
            var language => string.Create(language.Length, language, static (span, l) =>
                l.AsSpan().ToLowerInvariant(span)
            ),
        };
        return true;
    }
}
