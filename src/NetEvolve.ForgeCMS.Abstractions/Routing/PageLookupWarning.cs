namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>A file that was ignored, or a URL that is not served.</summary>
internal sealed record PageLookupWarning(string Code, string Message, string Path)
{
    public ContentDiagnosticArguments Arguments { get; init; } = ContentDiagnosticArguments.Empty;

    public const string IgnoredPage = "IgnoredPage";
    public const string IgnoredOverview = "IgnoredOverview";
    public const string DuplicateRoute = "DuplicateRoute";
    public const string InvalidPermalink = "InvalidPermalink";
    public const string InvalidAlias = "InvalidAlias";
    public const string InvalidPublishAt = "InvalidPublishAt";
    public const string ReviewStatusContradiction = "ReviewStatusContradiction";
}
