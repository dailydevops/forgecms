namespace NetEvolve.ForgeCMS.FlatFile.Content;

using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>
/// A problem found while reading content. Broken content never crashes and never stops the start; it produces
/// one of these instead. This is the single place where content problems are described, so that they can be
/// collected as diagnostics later.
/// </summary>
/// <param name="Code">A stable code, see the constants.</param>
/// <param name="Message">A human-readable message.</param>
/// <param name="Path">The path of the file or folder, relative to the content root.</param>
/// <param name="Line">The 1-based line, or <see langword="null"/> when unknown.</param>
/// <param name="Column">The 1-based column, or <see langword="null"/> when unknown.</param>
internal sealed record ContentDiagnostic(string Code, string Message, string Path, int? Line = null, int? Column = null)
{
    private readonly ContentDiagnosticArguments _arguments = ContentDiagnosticArguments.Empty;

    /// <summary>
    /// The named values behind <see cref="Message"/> (see the diagnostics documentation), so that a consumer can build a
    /// localized text; empty when none are given.
    /// </summary>
    public ContentDiagnosticArguments Arguments
    {
        get => _arguments;
        init => _arguments = value ?? ContentDiagnosticArguments.Empty;
    }

    /// <summary>The front matter is invalid or a typed key has the wrong type; the file is skipped.</summary>
    public const string InvalidFrontMatter = "InvalidFrontMatter";

    /// <summary>A symbolic link below the content root; it is not indexed.</summary>
    public const string SymbolicLink = "SymbolicLink";

    /// <summary>A collection folder does not exist.</summary>
    public const string MissingFolder = "MissingFolder";

    /// <summary>A file cannot be read.</summary>
    public const string Unreadable = "Unreadable";

    /// <summary>A file name is not a valid content path.</summary>
    public const string InvalidPath = "InvalidPath";

    /// <summary>Several pages of a collection claim the same URL; the route is not served, the files stay readable by path.</summary>
    public const string DuplicateRoute = "DuplicateRoute";

    /// <summary>The stored <c>owner</c> is not a valid subject identifier; the item is read as having no owner.</summary>
    public const string InvalidOwner = "InvalidOwner";
}
