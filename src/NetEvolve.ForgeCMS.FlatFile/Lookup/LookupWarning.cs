namespace NetEvolve.ForgeCMS.FlatFile.Lookup;

using System.Runtime.Serialization;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>A file that was ignored, or a URL that is not served, because of a conflict with other files.</summary>
/// <param name="Code">A stable code, see <see cref="IgnoredPage"/>, <see cref="IgnoredOverview"/>, <see cref="DuplicateRoute"/>, <see cref="InvalidPermalink"/> and <see cref="PermalinkCollision"/>.</param>
/// <param name="Message">A human-readable message.</param>
/// <param name="Path">The affected file path relative to the collection folder.</param>
public sealed record LookupWarning(string Code, string Message, string Path)
{
    private readonly ContentDiagnosticArguments _arguments = ContentDiagnosticArguments.Empty;

    /// <summary>
    /// The named values behind <see cref="Message"/> (see the diagnostics documentation), so that a consumer can build a
    /// localized text; empty when none are given.
    /// </summary>
    [IgnoreDataMember]
    public ContentDiagnosticArguments Arguments
    {
        get => _arguments;
        init => _arguments = value ?? ContentDiagnosticArguments.Empty;
    }

    // The arguments restate the message, so they are not part of the identity of a warning: two warnings are equal,
    // print and serialize as before the arguments existed.

    /// <inheritdoc/>
    public bool Equals(LookupWarning? other) =>
        other is not null
        && string.Equals(Code, other.Code, StringComparison.Ordinal)
        && string.Equals(Message, other.Message, StringComparison.Ordinal)
        && string.Equals(Path, other.Path, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Code, Message, Path);

    private bool PrintMembers(StringBuilder builder)
    {
        _ = builder
            .Append("Code = ")
            .Append(Code)
            .Append(", Message = ")
            .Append(Message)
            .Append(", Path = ")
            .Append(Path);
        return true;
    }

    /// <summary>A page file lost against a higher ranked page file.</summary>
    public const string IgnoredPage = "IgnoredPage";

    /// <summary>An <c>_index.md</c> overview lost against a page file.</summary>
    public const string IgnoredOverview = "IgnoredOverview";

    /// <summary>
    /// Several page files of a <c>{slug}</c> collection claim the same URL; none of them serves it.
    /// <see cref="Path"/> is the first of the files in ordinal order; the message names all of them.
    /// </summary>
    public const string DuplicateRoute = "DuplicateRoute";

    /// <summary>
    /// The <c>permalink</c> of a page is invalid and ignored; the page stays at its derived address.
    /// The message names the file and the (sanitized) value.
    /// </summary>
    public const string InvalidPermalink = "InvalidPermalink";

    /// <summary>
    /// A permalink is claimed by several pages, or equals the address of another page, overview or page-local asset;
    /// the address is not served. The message names every file. Reported by the route index, which sees all collections.
    /// </summary>
    public const string PermalinkCollision = "PermalinkCollision";

    /// <summary>
    /// An <c>aliases</c> value is invalid or beyond the limit and ignored; the page stays reachable. The message names
    /// the file and the (sanitized) value.
    /// </summary>
    public const string InvalidAlias = "InvalidAlias";

    /// <summary>
    /// The <c>publishAt</c> of a page is not a valid ISO 8601 date or time; the page stays hidden like a draft.
    /// The message names the file and the (sanitized) value.
    /// </summary>
    public const string InvalidPublishAt = "InvalidPublishAt";

    /// <summary>
    /// A page has <c>status: review</c> with <c>draft: false</c>; the page is published and the status is ignored.
    /// The message names the file.
    /// </summary>
    public const string ReviewStatusContradiction = "ReviewStatusContradiction";

    /// <summary>
    /// An alias equals an existing address or is claimed by several pages; it is not served. Reported by the route
    /// index, which sees all collections.
    /// </summary>
    public const string AliasCollision = "AliasCollision";
}
