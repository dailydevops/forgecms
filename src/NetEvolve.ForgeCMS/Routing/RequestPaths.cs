namespace NetEvolve.ForgeCMS.Routing;

using System.Diagnostics.CodeAnalysis;

/// <summary>Shape checks for request paths. They run before any index or cache access.</summary>
internal static class RequestPaths
{
    /// <summary>The longest path that is looked at.</summary>
    internal const int MaxLength = 2048;

    /// <summary>
    /// Checks that a path may be looked up: it starts with exactly one <c>/</c>, is at most <see cref="MaxLength"/>
    /// characters long and has no control character and no backslash.
    /// </summary>
    internal static bool IsAcceptable([NotNullWhen(true)] string? path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > MaxLength || path[0] != '/')
        {
            return false;
        }

        if (path.Length > 1 && path[1] == '/')
        {
            return false;
        }

        foreach (var c in path)
        {
            if (c == '\\' || char.IsControl(c))
            {
                return false;
            }
        }

        return true;
    }
}
