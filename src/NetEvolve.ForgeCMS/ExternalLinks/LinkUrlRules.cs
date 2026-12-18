namespace NetEvolve.ForgeCMS.ExternalLinks;

/// <summary>
/// The rules a link has to pass before it is requested, decided from its text alone: only <c>http</c> and
/// <c>https</c> (<c>//host</c> counts as <c>https</c>), no user information, no IP address as host, only the
/// effective ports 80 and 443. The address the host resolves to is judged later, at connect time.
/// </summary>
internal static class LinkUrlRules
{
    internal const int MaxLength = 2048;

    /// <summary>
    /// Parses a link target.
    /// </summary>
    /// <param name="raw">The target as written in Markdown.</param>
    /// <param name="uri">The parsed address, when it could be parsed (also when it is blocked).</param>
    /// <param name="reason">The reason it is blocked, or <see langword="null"/> when it may be requested.</param>
    /// <returns><see langword="false"/> when the target is not a web link at all and is ignored.</returns>
    internal static bool TryParse(string? raw, out Uri? uri, out BlockReason? reason)
    {
        uri = null;
        reason = null;
        var text = raw?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        string absolute;
        if (text.StartsWith("//", StringComparison.Ordinal))
        {
            absolute = "https:" + text;
        }
        else if (
            text.StartsWith("http:", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("https:", StringComparison.OrdinalIgnoreCase)
        )
        {
            absolute = text;
        }
        else
        {
            return false;
        }

        if (
            absolute.Length > MaxLength
            || absolute.Any(c => char.IsControl(c) || c == '\\')
            || !absolute.Contains("://", StringComparison.Ordinal)
            || !Uri.TryCreate(absolute, UriKind.Absolute, out uri)
        )
        {
            reason = BlockReason.Invalid;
            return true;
        }

        var start = absolute.IndexOf("://", StringComparison.Ordinal) + 3;
        var end = absolute.AsSpan(start).IndexOfAny("/?#");
        var authority = end < 0 ? absolute.AsSpan(start) : absolute.AsSpan(start, end);
        reason = authority.Contains('@') ? BlockReason.UserInfo : Validate(uri);
        return true;
    }

    /// <summary>Applies the rules to a parsed address (also used for every redirect target).</summary>
    internal static BlockReason? Validate(Uri uri)
    {
        if (!uri.IsAbsoluteUri || uri.Scheme is not ("http" or "https") || string.IsNullOrEmpty(uri.Host))
        {
            return BlockReason.Invalid;
        }

        if (uri.UserInfo.Length > 0)
        {
            return BlockReason.UserInfo;
        }

        if (uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6 || LooksNumeric(uri.Host))
        {
            return BlockReason.IpLiteral;
        }

        if (uri.HostNameType != UriHostNameType.Dns)
        {
            return BlockReason.Invalid;
        }

        return uri.Port is 80 or 443 ? null : BlockReason.Port;
    }

    /// <summary>The key of a link for the cache: scheme, host, port, path and query; no fragment.</summary>
    internal static string Key(Uri uri) => uri.GetLeftPart(UriPartial.Query);

    /// <summary>Scheme, host and path only, cut and cleaned; never user information, query or fragment.</summary>
    internal static string Display(Uri? uri)
    {
        if (uri is null)
        {
            return "(invalid address)";
        }

        var port = uri.IsDefaultPort
            ? string.Empty
            : ":" + uri.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var shown = $"{uri.Scheme}://{uri.Host}{port}{uri.AbsolutePath}";
        return Abstractions.Diagnostics.ContentDiagnosticText.Clean(shown.Length > 100 ? shown[..100] : shown);
    }

    // A last label of digits or 0x-hex is read as a number by many resolvers (http://2130706433/).
    private static bool LooksNumeric(string host)
    {
        var last = host.TrimEnd('.');
        last = last[(last.LastIndexOf('.', StringComparison.Ordinal) + 1)..];
        return last.Length > 0
            && (
                last.All(char.IsAsciiDigit)
                || (last.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && last[2..].All(char.IsAsciiHexDigit))
            );
    }
}
