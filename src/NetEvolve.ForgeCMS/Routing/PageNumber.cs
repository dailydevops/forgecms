namespace NetEvolve.ForgeCMS.Routing;

using System.Globalization;

/// <summary>Parses the page number of an overview address.</summary>
internal static class PageNumber
{
    /// <summary>
    /// Accepts a plain positive integer: ASCII digits only, no sign, no leading zero, within <see cref="int"/>.
    /// </summary>
    internal static bool TryParse(string? text, out int page)
    {
        page = 0;
        return !string.IsNullOrEmpty(text)
            && text[0] != '0'
            && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out page);
    }

    /// <summary>Checks that the offset of a page fits the page query of the store.</summary>
    internal static bool FitsOffset(int page, int pageSize) => (long)(page - 1) * pageSize <= int.MaxValue;
}
