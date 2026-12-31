namespace NetEvolve.ForgeCMS.Translation.DeepL;

using System.Text.RegularExpressions;

/// <summary>Maps BCP 47 tags to the language codes of the DeepL API.</summary>
internal static partial class DeepLLanguages
{
    [GeneratedRegex(@"^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Tag();

    /// <summary>The source language is the primary subtag only (DeepL rejects regions there); <c>zh-Hant</c> is <c>ZH</c>.</summary>
    internal static bool TryMapSource(string? tag, out string code)
    {
        code = string.Empty;
        if (tag is null || !Tag().IsMatch(tag))
        {
            return false;
        }

        code = tag.Split('-')[0].ToUpperInvariant();
        return true;
    }

    /// <summary>
    /// The target language keeps the region only where DeepL distinguishes variants (<c>EN-US</c>, <c>EN-GB</c>, <c>PT-BR</c>, <c>PT-PT</c>);
    /// Chinese maps to <c>ZH-HANS</c> or <c>ZH-HANT</c>; every other region is dropped (<c>de-DE</c> is <c>DE</c>).
    /// </summary>
    internal static bool TryMapTarget(string? tag, out string code)
    {
        code = string.Empty;
        if (tag is null || !Tag().IsMatch(tag))
        {
            return false;
        }

        var parts = tag.ToUpperInvariant().Split('-');
        code = parts[0] switch
        {
            "ZH" => parts.Skip(1).Any(p => p is "HANT" or "TW" or "HK" or "MO") ? "ZH-HANT" : "ZH-HANS",
            "EN" or "PT" when parts.Length > 1 && parts[1].Length == 2 => $"{parts[0]}-{parts[1]}",
            var language => language,
        };
        return true;
    }
}
