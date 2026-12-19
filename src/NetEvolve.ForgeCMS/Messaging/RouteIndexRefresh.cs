namespace NetEvolve.ForgeCMS.Messaging;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>
/// Brings the route index up to date after a command wrote a content file, before the change event is published.
/// A failure never fails the command: the file is written, so the error is logged and reported and the old index
/// state stays until the next watcher pass.
/// </summary>
internal static partial class RouteIndexRefresh
{
    internal const string DiagnosticOwner = "core.refresh";

    internal static async ValueTask RunAsync(
        IContentRouteIndex index,
        IContentDiagnosticsSink? sink,
        ILogger logger,
        ContentPath path,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await index.RefreshAsync(cancellationToken).ConfigureAwait(false);
            Report(sink, logger, path, []);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var file = ContentDiagnosticText.Clean(path.Value);
            LogFailed(logger, ex, file);
            Report(
                sink,
                logger,
                path,
                [
                    new ContentDiagnosticEntry(
                        ContentDiagnosticSeverity.Warning,
                        ContentDiagnosticCodes.RouteIndexRefreshFailed,
                        path.Value,
                        null,
                        null,
                        $"The route index could not be refreshed after '{file}' was written ({ex.GetType().Name}); it keeps its old state until the next file watcher pass."
                    )
                    {
                        Arguments = ContentDiagnosticArguments.Of(("file", path.Value), ("detail", ex.GetType().Name)),
                    },
                ]
            );
        }
    }

    // Replaces the entry of this file: empty after a successful refresh. Entries of other files are cleared by the
    // route index after its next successful build.
    private static void Report(
        IContentDiagnosticsSink? sink,
        ILogger logger,
        ContentPath path,
        IReadOnlyCollection<ContentDiagnosticEntry> entries
    )
    {
        try
        {
            sink?.ReplaceForSource(DiagnosticOwner, path.Value, entries);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogReportFailed(logger, ex);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Refreshing the route index after '{File}' was written failed; the old state is kept until the next file watcher pass."
    )]
    private static partial void LogFailed(ILogger logger, Exception exception, string file);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reporting the failed route index refresh failed.")]
    private static partial void LogReportFailed(ILogger logger, Exception exception);
}
