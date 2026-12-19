namespace NetEvolve.ForgeCMS.Plugins.GitHub;

/// <summary>The rules for <c>owner/name</c>: letters, digits, <c>-</c>, <c>_</c>, <c>.</c>; owner up to 39, name up to 100 characters.</summary>
internal static class GitHubRepositoryName
{
    internal const int MaxOwnerLength = 39;
    internal const int MaxNameLength = 100;

    internal static bool IsValid(string? value)
    {
        if (value is null)
        {
            return false;
        }

        var slash = value.IndexOf('/', StringComparison.Ordinal);
        return slash > 0
            && IsPart(value.AsSpan(0, slash), MaxOwnerLength)
            && IsPart(value.AsSpan(slash + 1), MaxNameLength);
    }

    private static bool IsPart(ReadOnlySpan<char> part, int max)
    {
        if (part.IsEmpty || part.Length > max || part is "." or "..")
        {
            return false;
        }

        foreach (var c in part)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.'))
            {
                return false;
            }
        }

        return true;
    }
}
