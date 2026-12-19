namespace NetEvolve.ForgeCMS.Messaging;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.Pulse.Extensibility;

/// <summary>The review state of an item and the steps the four review handlers share.</summary>
internal static class ReviewRules
{
    internal const string StatusKey = "status";
    internal const string PublishAtKey = "publishAt";

    /// <summary>"In review" is <c>draft: true</c> plus <c>status: review</c>.</summary>
    internal static bool IsInReview(ContentItem item) => item.Draft && HasReviewStatus(item.Metadata);

    internal static bool HasReviewStatus(IReadOnlyDictionary<string, object?> metadata) =>
        metadata.Any(p =>
            string.Equals(p.Key, StatusKey, StringComparison.OrdinalIgnoreCase)
            && p.Value is string text
            && string.Equals(text, "review", StringComparison.OrdinalIgnoreCase)
        );

    /// <summary>Copies the metadata without the given keys (ignoring case), then sets the given status if any.</summary>
    internal static Dictionary<string, object?> With(
        IReadOnlyDictionary<string, object?> metadata,
        string? status,
        bool dropPublishAt
    )
    {
        var result = metadata
            .Where(p =>
                !string.Equals(p.Key, StatusKey, StringComparison.OrdinalIgnoreCase)
                && !(dropPublishAt && string.Equals(p.Key, PublishAtKey, StringComparison.OrdinalIgnoreCase))
            )
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        if (status is not null)
        {
            result[StatusKey] = status;
        }

        return result;
    }

    internal static InvalidReviewTransitionException Invalid() => new();

    internal static void CheckVersion(ContentItem existing, ContentVersion expected)
    {
        if (existing.Version != expected)
        {
            throw new ContentConflictException(existing.Path);
        }
    }

    /// <summary>Saves the changed item against the expected version, refreshes the route index and publishes the event.</summary>
    internal static async Task<ContentItem> SaveAsync(
        IContentStore store,
        IMediator mediator,
        IContentRouteIndex index,
        IContentDiagnosticsSink? sink,
        ILogger logger,
        ContentItem changed,
        ContentVersion expected,
        string subjectId,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var saved = await store.SaveAsync(changed, expected, ct).ConfigureAwait(false);
        // The event promises that the route index reflects the change.
        await RouteIndexRefresh.RunAsync(index, sink, logger, saved.Path, ct).ConfigureAwait(false);
        await mediator
            .PublishAsync(
                new ContentChanged
                {
                    ContentId = saved.Id,
                    Path = saved.Path,
                    Kind = ChangeKind.Updated,
                    Version = saved.Version,
                    SubjectId = subjectId,
                },
                ct
            )
            .ConfigureAwait(false);
        return saved;
    }

    /// <summary>The own item of the actor; anything else is refused without telling whether it exists.</summary>
    internal static async Task<ContentItem> OwnItemAsync(
        IContentStore store,
        ContentPath path,
        CommandAccess access,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await access.RequireAsync(CmsRight.EditOwn, ct).ConfigureAwait(false);
        var existing = await store.GetAsync(path, ct).ConfigureAwait(false);
        return existing is not null && existing.OwnerId == access.Actor.SubjectId
            ? existing
            : throw CommandAccess.Denied(CmsRight.EditAny);
    }
}
