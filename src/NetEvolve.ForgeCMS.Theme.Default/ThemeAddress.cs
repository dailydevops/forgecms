namespace NetEvolve.ForgeCMS.Theme.Standard;

/// <summary>Turns untrusted addresses into values that are safe for an <c>href</c> attribute.</summary>
internal static class ThemeAddress
{
    /// <summary>Returns the address when it is a same-site path or an http/https address; otherwise <see langword="null"/>.</summary>
    internal static string? Href(Uri? uri)
    {
        if (uri is null)
        {
            return null;
        }

        var text = uri.OriginalString;
        // A path such as "/docs" parsed as RelativeOrAbsolute becomes a file URI on Unix.
        var isPath = !uri.IsAbsoluteUri || (uri.IsFile && text.StartsWith('/', StringComparison.Ordinal));
        if (isPath)
        {
            return
                text.Length > 0
                && !text.StartsWith("//", StringComparison.Ordinal)
                && !text.Contains('\\', StringComparison.Ordinal)
                ? text
                : null;
        }

        return uri.Scheme is "http" or "https" ? uri.AbsoluteUri : null;
    }

    /// <summary>Formats a date as <c>yyyy-MM-dd</c>.</summary>
    internal static string Day(DateTimeOffset date) =>
        date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
