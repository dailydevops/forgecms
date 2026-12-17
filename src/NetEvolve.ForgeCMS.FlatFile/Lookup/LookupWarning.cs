namespace NetEvolve.ForgeCMS.FlatFile.Lookup;

/// <summary>A file that was ignored, or a URL that is not served, because of a conflict with other files.</summary>
/// <param name="Code">A stable code, see <see cref="IgnoredPage"/>, <see cref="IgnoredOverview"/> and <see cref="DuplicateRoute"/>.</param>
/// <param name="Message">A human-readable message.</param>
/// <param name="Path">The affected file path relative to the collection folder.</param>
public sealed record LookupWarning(string Code, string Message, string Path)
{
    /// <summary>A page file lost against a higher ranked page file.</summary>
    public const string IgnoredPage = "IgnoredPage";

    /// <summary>An <c>_index.md</c> overview lost against a page file.</summary>
    public const string IgnoredOverview = "IgnoredOverview";

    /// <summary>
    /// Several page files of a <c>{slug}</c> collection claim the same URL; none of them serves it.
    /// <see cref="Path"/> is the first of the files in ordinal order; the message names all of them.
    /// </summary>
    public const string DuplicateRoute = "DuplicateRoute";
}
