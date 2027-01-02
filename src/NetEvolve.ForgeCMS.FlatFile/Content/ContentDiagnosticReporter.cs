namespace NetEvolve.ForgeCMS.FlatFile.Content;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.FlatFile.Lookup;

/// <summary>
/// Passes the problems found by a scan to the optional <see cref="IContentDiagnosticsSink"/>. A store without a sink
/// reports nothing and keeps logging. A failing sink is logged and never reaches the caller.
/// </summary>
internal static partial class ContentDiagnosticReporter
{
    internal const string ContentOwner = "flatfile.content";
    internal const string RouteOwner = "flatfile.routes";
    internal const string AssetOwner = "flatfile.assets";

    // The owner of the core's entries for a failed route index refresh (RouteIndexRefresh.DiagnosticOwner in the core).
    // A literal: the FlatFile project sees only Abstractions, and a shared constant would need a public member there.
    // A test compares both.
    internal const string RefreshOwner = "core.refresh";

    /// <summary>The diagnostic code of a scan problem; both lookup losers are reported as <c>IgnoredFile</c>.</summary>
    internal static string CodeOf(string code) =>
        code is LookupWarning.IgnoredPage or LookupWarning.IgnoredOverview ? ContentDiagnosticCodes.IgnoredFile : code;

    internal static ContentDiagnosticEntry ToEntry(ContentDiagnostic d) =>
        new(ContentDiagnosticSeverity.Warning, CodeOf(d.Code), d.Path, d.Line, d.Column, d.Message)
        {
            Arguments = d.Arguments,
        };

    /// <summary>Replaces everything <paramref name="owner"/> reported before.</summary>
    internal static void ReportAll(
        IContentDiagnosticsSink? sink,
        ILogger logger,
        string owner,
        IEnumerable<ContentDiagnostic> diagnostics
    ) => ReportEntries(sink, logger, owner, diagnostics.Select(ToEntry));

    /// <summary>Replaces everything <paramref name="owner"/> reported before.</summary>
    internal static void ReportEntries(
        IContentDiagnosticsSink? sink,
        ILogger logger,
        string owner,
        IEnumerable<ContentDiagnosticEntry> entries
    )
    {
        if (sink is null)
        {
            return;
        }

        try
        {
            sink.ReplaceAll(owner, [.. entries]);
        }
        catch (Exception ex)
        {
            LogSinkFailed(logger, owner, ex);
        }
    }

    /// <summary>Replaces what <paramref name="owner"/> reported for one file.</summary>
    internal static void ReportFile(
        IContentDiagnosticsSink? sink,
        ILogger logger,
        string owner,
        string path,
        IEnumerable<ContentDiagnostic> diagnostics
    )
    {
        if (sink is null)
        {
            return;
        }

        try
        {
            sink.ReplaceForSource(owner, path, [.. diagnostics.Select(ToEntry)]);
        }
        catch (Exception ex)
        {
            LogSinkFailed(logger, owner, ex);
        }
    }

    /// <summary>Tells the sink that an index was rebuilt; the core then checks the links again.</summary>
    internal static void Rebuilt(IContentDiagnosticsSink? sink, ILogger logger)
    {
        if (sink is null)
        {
            return;
        }

        try
        {
            sink.NotifyIndexRebuilt();
        }
        catch (Exception ex)
        {
            LogSinkFailed(logger, "rebuild", ex);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The diagnostics sink failed for '{Owner}'; the report is skipped."
    )]
    private static partial void LogSinkFailed(ILogger logger, string owner, Exception exception);
}
