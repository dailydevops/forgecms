namespace ForgeThemeProject;

/// <summary>Turns addresses that may come from content into values that are safe for an <c>href</c> attribute.</summary>
internal static class ThemeAddress
{
    /// <summary>Returns the address when it is a path of this site or an http or https address; otherwise <see langword="null"/>.</summary>
    internal static string? Href(Uri? uri)
    {
        if (uri is null)
        {
            return null;
        }

        var text = uri.OriginalString;
        // A path such as "/docs" parsed as RelativeOrAbsolute becomes a file URI on Unix.
        if (!uri.IsAbsoluteUri || (uri.IsFile && text.StartsWith('/')))
        {
            return text.Length > 0 && !text.StartsWith("//", StringComparison.Ordinal) && !text.Contains('\\')
                ? text
                : null;
        }

        return uri.Scheme is "http" or "https" ? uri.AbsoluteUri : null;
    }
}
