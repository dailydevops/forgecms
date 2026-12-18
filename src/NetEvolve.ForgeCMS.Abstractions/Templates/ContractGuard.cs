namespace NetEvolve.ForgeCMS.Abstractions.Templates;

internal static class ContractGuard
{
    /// <summary>A site-relative address: one leading slash, no <c>//</c>, no backslash, no control character.</summary>
    internal static Uri SiteRelative(Uri value, string paramName)
    {
        ArgumentNullException.ThrowIfNull(value);
        var text = value.OriginalString;
        if (
            value.IsAbsoluteUri
            || text.Length == 0
            || text[0] != '/'
            || text.Contains("//", StringComparison.Ordinal)
            || text.Contains('\\', StringComparison.Ordinal)
            || text.Any(char.IsControl)
        )
        {
            throw new ArgumentException("The address must be site-relative, for example '/assets/a.png'.", paramName);
        }

        return value;
    }

    /// <summary>An absolute address with the scheme <c>http</c> or <c>https</c>.</summary>
    internal static Uri HttpAbsolute(Uri value, string paramName)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!value.IsAbsoluteUri || value.Scheme is not ("http" or "https"))
        {
            throw new ArgumentException("The address must be absolute with the scheme http or https.", paramName);
        }

        return value;
    }
}
