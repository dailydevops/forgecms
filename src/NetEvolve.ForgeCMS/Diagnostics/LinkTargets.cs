namespace NetEvolve.ForgeCMS.Diagnostics;

using System.Text;

/// <summary>
/// Parses Markdown link targets. Pure string work: nothing is resolved against a file system and nothing is
/// requested. Relative targets resolve against the address of the page the way a browser does.
/// </summary>
internal static class LinkTargets
{
    internal const int MaxLength = 2048;

    private static readonly UTF8Encoding Strict = new(false, true);

    /// <summary>Classifies a target.</summary>
    /// <param name="url">The target as written in Markdown.</param>
    /// <param name="pageAddress">The public address of the page that contains the link, or <see langword="null"/> when it has none.</param>
    internal static LinkTarget Classify(string? url, string? pageAddress)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return new(LinkTargetKind.Ignore);
        }

        var target = url.Trim();
        if (target.Length > MaxLength || target.Any(c => char.IsControl(c) || c == '\\'))
        {
            return new(LinkTargetKind.Invalid);
        }

        if (target[0] == '#')
        {
            return new(LinkTargetKind.Ignore);
        }

        if (target.StartsWith("//", StringComparison.Ordinal))
        {
            return new(LinkTargetKind.External);
        }

        var end = target.AsSpan().IndexOfAny(":/?#");
        if (end > 0 && target[end] == ':' && IsScheme(target.AsSpan(0, end)))
        {
            return new(LinkTargetKind.External);
        }

        var cut = target.AsSpan().IndexOfAny("?#");
        var path = cut < 0 ? target : target[..cut];
        if (path.Length == 0)
        {
            return new(LinkTargetKind.Ignore);
        }

        var absolute = path[0] == '/';
        if (!absolute && pageAddress is null)
        {
            return new(LinkTargetKind.Ignore);
        }

        var stack = new List<string>();
        if (!absolute)
        {
            stack.AddRange(pageAddress!.Split('/', StringSplitOptions.RemoveEmptyEntries));
            // The address of a folder page ends with a slash and is the base itself; otherwise the last segment is the file.
            if (stack.Count > 0 && pageAddress[^1] != '/')
            {
                stack.RemoveAt(stack.Count - 1);
            }
        }

        var segments = path.Split('/');
        for (var i = absolute ? 1 : 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment.Contains('%', StringComparison.Ordinal))
            {
                // An encoded dot segment is never followed, it is invalid.
                var decoded = Decode(segment);
                if (decoded is null or "." or ".." || decoded.Contains('/', StringComparison.Ordinal))
                {
                    return new(LinkTargetKind.Invalid);
                }

                segment = decoded;
            }

            switch (segment)
            {
                case "" when i == segments.Length - 1:
                case ".":
                    break;
                case "":
                    return new(LinkTargetKind.Invalid);
                case "..":
                    if (stack.Count == 0)
                    {
                        return new(LinkTargetKind.Invalid);
                    }

                    stack.RemoveAt(stack.Count - 1);
                    break;
                default:
                    stack.Add(segment);
                    break;
            }
        }

        var result = stack.Count == 0 ? "/" : "/" + string.Join('/', stack);
        return result.Length > MaxLength ? new(LinkTargetKind.Invalid) : new(LinkTargetKind.Internal, result);
    }

    private static bool IsScheme(ReadOnlySpan<char> value)
    {
        if (!char.IsAsciiLetter(value[0]))
        {
            return false;
        }

        foreach (var c in value)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('+' or '-' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    // Percent-decodes one segment as strict UTF-8; null for a malformed sequence or a control character.
    private static string? Decode(string segment)
    {
        var bytes = new List<byte>(segment.Length);
        var i = 0;
        while (i < segment.Length)
        {
            if (segment[i] != '%')
            {
                var next = segment.IndexOf('%', i, StringComparison.Ordinal);
                var end = next < 0 ? segment.Length : next;
                bytes.AddRange(Encoding.UTF8.GetBytes(segment[i..end]));
                i = end;
                continue;
            }

            if (
                i + 2 >= segment.Length
                || !byte.TryParse(
                    segment.AsSpan(i + 1, 2),
                    System.Globalization.NumberStyles.AllowHexSpecifier,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var value
                )
            )
            {
                return null;
            }

            bytes.Add(value);
            i += 3;
        }

        try
        {
            var text = Strict.GetString([.. bytes]);
            return text.Any(c => char.IsControl(c) || c == '\\') ? null : text;
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }
}
