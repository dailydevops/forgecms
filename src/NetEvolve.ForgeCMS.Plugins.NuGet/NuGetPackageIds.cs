namespace NetEvolve.ForgeCMS.Plugins.NuGet;

using System.Collections.Frozen;

/// <summary>
/// The package ids the host allows. An id has 1 to <see cref="MaxIdLength"/> ASCII letters, digits, <c>-</c>, <c>_</c>
/// and <c>.</c>, starts and ends with a letter or digit and has no empty segment; ids compare ignoring case.
/// </summary>
internal sealed class NuGetPackageIds
{
    /// <summary>The longest id (nuget.org limits an id to 100 characters).</summary>
    internal const int MaxIdLength = 100;

    /// <summary>The most ids a host may list.</summary>
    internal const int MaxCount = 20;

    private readonly FrozenSet<string> _ids;

    private NuGetPackageIds(string[] ordered)
    {
        Ordered = ordered;
        _ids = ordered.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Gets the allowed ids in the order the host gave them, without duplicates.</summary>
    internal IReadOnlyList<string> Ordered { get; }

    /// <summary>Checks one id against the id rules.</summary>
    internal static bool IsValid(string? id)
    {
        if (
            id is not { Length: > 0 and <= MaxIdLength }
            || !char.IsAsciiLetterOrDigit(id[0])
            || !char.IsAsciiLetterOrDigit(id[^1])
        )
        {
            return false;
        }

        for (var i = 0; i < id.Length; i++)
        {
            var c = id[i];
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') || (c == '.' && id[i - 1] == '.'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Validates the host's list.</summary>
    /// <exception cref="ArgumentException">The list has more than <see cref="MaxCount"/> entries or an invalid entry.</exception>
    internal static NuGetPackageIds Create(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var list = ids.ToList();
        if (list.Count > MaxCount)
        {
            throw new ArgumentException(
                $"The NuGet plugin accepts at most {MaxCount} package ids, but {list.Count} were given.",
                nameof(ids)
            );
        }

        foreach (var id in list.Where(static id => !IsValid(id)))
        {
            throw new ArgumentException(
                $"The NuGet package id '{id}' is invalid; use 1 to {MaxIdLength} ASCII letters, digits, '-', '_' and '.', starting and ending with a letter or digit.",
                nameof(ids)
            );
        }

        return new([.. list.Distinct(StringComparer.OrdinalIgnoreCase)]);
    }

    /// <summary>Gets whether the host listed <paramref name="id"/>.</summary>
    internal bool Contains(string id) => _ids.Contains(id);
}
