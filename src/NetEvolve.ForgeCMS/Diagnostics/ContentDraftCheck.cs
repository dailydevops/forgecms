namespace NetEvolve.ForgeCMS.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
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
internal sealed partial class ContentDraftCheck(
    IServiceScopeFactory scopes,
    ILogger<ContentDraftCheck> logger,
    IOptions<ForgeCmsOptions>? options = null
) : IContentDraftCheck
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
                        {
                            Arguments = ContentDiagnosticArguments.Of(("kind", "draft"), ("reason", "tooLong")),
                        }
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
                            {
                                Arguments = result.Arguments,
                            }
                        )
                    );
                }
            }

            // The address after saving: the permalink when valid, else the derived one. Relative references resolve
            // against it, for a new page and for a stored one whose permalink the draft changes.
            var usable = permalink is { Length: <= MaxPermalinkLength } ? permalink : null;
            var target = await index.GetProspectiveAddressAsync(path, usable, ct).ConfigureAwait(false);

            // The index names every address this item would claim that another item has, with the rules of indexing:
            // indexing serves neither claimant, so the page or one of its files would answer "not found".
            foreach (var collision in await index.GetProspectiveCollisionsAsync(path, usable, ct).ConfigureAwait(false))
            {
                entries.Add(
                    Clean(
                        new(ContentDiagnosticSeverity.Error, collision.Code, path.Value, null, null, collision.Message)
                        {
                            Arguments = collision.Arguments,
                        }
                    )
                );
            }

            // A file that cannot follow the permalink is served nowhere after saving; saving is still possible, so it
            // is a warning. The file name is untrusted: Clean limits control characters, markup and length.
            foreach (var file in await index.GetProspectiveUnmovedFilesAsync(path, usable, ct).ConfigureAwait(false))
            {
                entries.Add(
                    Clean(
                        new(
                            ContentDiagnosticSeverity.Warning,
                            ContentDiagnosticCodes.AssetNotMoved,
                            path.Value,
                            null,
                            null,
                            $"The page-local file '{file.FileName}' does not follow the permalink '{usable}' and would not be served: {file.Reason}."
                        )
                        {
                            Arguments = file.ReasonCode is null
                                ? ContentDiagnosticArguments.Empty
                                : ContentDiagnosticArguments.Of(
                                    ("kind", "draft"),
                                    ("file", file.FileName),
                                    ("permalink", usable ?? string.Empty),
                                    ("reason", file.ReasonCode)
                                ),
                        }
                    )
                );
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
                    ct,
                    options?.Value.DisableHtml ?? false,
                    async token => target ?? (await index.GetAddressAsync(path, token).ConfigureAwait(false))?.Address
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogCheckFailed(logger, ContentDiagnosticText.Clean(path.Value), ex);
        }

        return entries;
    }

    public ValueTask<IReadOnlyList<ContentDiagnosticEntry>> CheckPublishAtAsync(
        ContentPath path,
        string? publishAt,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (publishAt is null || PublishAtRules.TryParse(publishAt, out _))
        {
            return ValueTask.FromResult<IReadOnlyList<ContentDiagnosticEntry>>([]);
        }

        var value = $"'{ContentDiagnosticText.Clean(publishAt)}'";
        return ValueTask.FromResult<IReadOnlyList<ContentDiagnosticEntry>>([
            Clean(
                new(
                    ContentDiagnosticSeverity.Warning,
                    ContentDiagnosticCodes.InvalidPublishAt,
                    path.Value,
                    null,
                    null,
                    $"The publishAt value {value} is not a valid ISO 8601 date or time; the page stays hidden like a draft."
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(
                        ("kind", "draft"),
                        ("file", path.Value),
                        ("value", value)
                    ),
                }
            ),
        ]);
    }

    private static ContentDiagnosticEntry Clean(ContentDiagnosticEntry entry) =>
        entry with
        {
            SourcePath = ContentDiagnosticText.Clean(entry.SourcePath),
            Message = ContentDiagnosticText.Clean(entry.Message),
        };

    // The arguments are bounded and cleaned where they are created (ContentDiagnosticArguments), so they need no second pass.

    [LoggerMessage(Level = LogLevel.Warning, Message = "The draft of '{Path}' could not be checked completely.")]
    private static partial void LogCheckFailed(ILogger logger, string path, Exception exception);
}
