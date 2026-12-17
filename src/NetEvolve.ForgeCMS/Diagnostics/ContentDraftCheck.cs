namespace NetEvolve.ForgeCMS.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// <see cref="IContentDraftCheck"/>: the link rules of <see cref="DocumentLinkWalk"/> (the same code as the background
/// pass) and the permalink rules of the route index. Pure: nothing is stored, nothing goes to
/// <see cref="IContentDiagnosticsSink"/>, nothing is requested. A failure of the index is logged and the entries found
/// so far are returned.
/// </summary>
internal sealed partial class ContentDraftCheck(IServiceScopeFactory scopes, ILogger<ContentDraftCheck> logger)
    : IContentDraftCheck
{
    /// <summary>The longest permalink that is looked at; longer values are invalid without a lookup.</summary>
    internal const int MaxPermalinkLength = 2048;

    public async ValueTask<IReadOnlyList<ContentDiagnosticEntry>> CheckAsync(
        ContentPath path,
        string markdown,
        string? permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(markdown);

        var entries = new List<ContentDiagnosticEntry>();
        var scope = scopes.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        var services = scope.ServiceProvider;
        if (services.GetService<IContentRouteIndex>() is not { } index)
        {
            return entries;
        }

        try
        {
            if (permalink is not null)
            {
                var result =
                    permalink.Length > MaxPermalinkLength
                        ? new PermalinkValidation(
                            false,
                            ContentDiagnosticCodes.InvalidPermalink,
                            $"The permalink is longer than {MaxPermalinkLength} characters."
                        )
                        : await index.ValidatePermalinkAsync(path, permalink, ct).ConfigureAwait(false);
                if (!result.IsValid)
                {
                    entries.Add(
                        Clean(
                            new(
                                ContentDiagnosticSeverity.Error,
                                result.Code ?? ContentDiagnosticCodes.InvalidPermalink,
                                path.Value,
                                null,
                                null,
                                result.Message ?? "The permalink is invalid."
                            )
                        )
                    );
                }
            }

            var resolver = new LinkResolver(
                index,
                services.GetService<IAssetStore>(),
                services.GetService<ReservedPathPolicy>()
            );
            var links = 0;
            await DocumentLinkWalk
                .RunAsync(
                    resolver,
                    path,
                    markdown,
                    entry =>
                    {
                        if (links++ < ContentDiagnosticsCollector.MaxPerSource)
                        {
                            entries.Add(Clean(entry));
                        }
                    },
                    ct
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogCheckFailed(logger, ContentDiagnosticText.Clean(path.Value), ex);
        }

        return entries;
    }

    private static ContentDiagnosticEntry Clean(ContentDiagnosticEntry entry) =>
        entry with
        {
            SourcePath = ContentDiagnosticText.Clean(entry.SourcePath),
            Message = ContentDiagnosticText.Clean(entry.Message),
        };

    [LoggerMessage(Level = LogLevel.Warning, Message = "The draft of '{Path}' could not be checked completely.")]
    private static partial void LogCheckFailed(ILogger logger, string path, Exception exception);
}
