namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>
/// The request path prefixes that ForgeCMS never renders: the <see cref="FixedPrefixes"/> plus the prefixes the host
/// adds through <c>ForgeCmsOptions.ReservedPrefixes</c>. A permalink at or below one of them is invalid. The core
/// registers one instance in the service collection (after validating the host's entries once); a store's route index
/// resolves it optionally and applies <see cref="IsReserved"/> to every permalink and every address a page-local file
/// would move to, so that such a permalink is treated like any other invalid permalink. A store that does not apply it
/// is still safe: the core refuses to serve the address, but the page is then unreachable.
/// The set is fixed for the lifetime of the host (the options are read once at start).
/// </summary>
public sealed class ReservedPrefixSet
{
    /// <summary>The prefixes of the framework itself, in this single list for the core and every route index.</summary>
    public static IReadOnlyList<string> FixedPrefixes { get; } =
    ["/media", "/_framework", "/_content", "/_blazor", "/_forgecms"];

    /// <summary>Gets the set that holds only the <see cref="FixedPrefixes"/>.</summary>
    public static ReservedPrefixSet Default { get; } = new([]);

    private readonly string[] _prefixes;

    /// <summary>Initializes a new instance of the <see cref="ReservedPrefixSet"/> class.</summary>
    /// <param name="hostPrefixes">
    /// The host's additional prefixes. The caller has validated them: each starts with <c>/</c>, is not the root, has no
    /// trailing slash. An entry that does not match this form never matches a path.
    /// </param>
    public ReservedPrefixSet(IEnumerable<string> hostPrefixes)
    {
        ArgumentNullException.ThrowIfNull(hostPrefixes);

        _prefixes = [.. FixedPrefixes, .. hostPrefixes];
    }

    /// <summary>Checks whether a path equals a reserved prefix or lies below it (per segment, ignoring case).</summary>
    /// <param name="path">A request path or a permalink, without a trailing slash.</param>
    /// <returns><see langword="true"/> when the path is reserved.</returns>
    public bool IsReserved(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        foreach (var prefix in _prefixes)
        {
            if (
                path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && (path.Length == prefix.Length || path[prefix.Length] == '/')
            )
            {
                return true;
            }
        }

        return false;
    }
}
