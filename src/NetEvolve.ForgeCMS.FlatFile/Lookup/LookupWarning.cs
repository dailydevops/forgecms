namespace NetEvolve.ForgeCMS.FlatFile.Lookup;

/// <summary>A file that was ignored because a higher ranked file serves the same URL.</summary>
/// <param name="Code">A stable code, see <see cref="IgnoredPage"/> and <see cref="IgnoredOverview"/>.</param>
/// <param name="Message">A human-readable message.</param>
/// <param name="Path">The ignored file path relative to the collection folder.</param>
public sealed record LookupWarning(string Code, string Message, string Path)
{
    /// <summary>A page file lost against a higher ranked page file.</summary>
    public const string IgnoredPage = "IgnoredPage";

    /// <summary>An <c>_index.md</c> overview lost against a page file.</summary>
    public const string IgnoredOverview = "IgnoredOverview";
}
