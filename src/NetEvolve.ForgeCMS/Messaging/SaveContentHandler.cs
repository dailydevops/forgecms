namespace NetEvolve.ForgeCMS.Messaging;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.Pulse.Extensibility;
using NetEvolve.Pulse.Extensibility.Attributes;

[PulseHandler]
internal sealed class SaveContentHandler(
    IContentStore store,
    IMediator mediator,
    IContentRouteIndex index,
    ILogger<SaveContentHandler> logger,
    ISiteConfigurationProvider? configuration = null,
    ICmsAuthorizer? authorizer = null,
    ICurrentActorService? actors = null,
    IContentDiagnosticsSink? sink = null,
    ContentTypeRegistry? contentTypes = null
) : ICommandHandler<SaveContent, ContentItem>
{
    // Front matter keys that decide visibility, addresses and ownership; only an actor who may edit all content sets them.
    private static readonly string[] ReservedKeys =
    [
        "cascade",
        "slot",
        "permalink",
        "owner",
        "author",
        "authors",
        "publishAt",
    ];

    public async Task<ContentItem> HandleAsync(SaveContent command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var access = await CommandAccess.ResolveAsync(authorizer, actors, cancellationToken).ConfigureAwait(false);
        var (owner, keepReview) = await AuthorizeAsync(command, access, cancellationToken).ConfigureAwait(false);
        // After the permission checks, so that a refused actor learns nothing about the content type.
        if (contentTypes?.Validate(command.Item) is { Count: > 0 } errors)
        {
            throw new ContentValidationException(command.Item.Path, errors);
        }

        var metadata = keepReview ? ReviewRules.With(command.Item.Metadata, "review", false) : command.Item.Metadata;

        var saved = await store
            .SaveAsync(
                command.Item with
                {
                    OwnerId = owner,
                    LastModifiedById = access.Actor.SubjectId,
                    Metadata = metadata,
                },
                command.ExpectedVersion,
                cancellationToken
            )
            .ConfigureAwait(false);
        // The event promises that the route index reflects the change.
        await RouteIndexRefresh.RunAsync(index, sink, logger, saved.Path, cancellationToken).ConfigureAwait(false);
        await mediator
            .PublishAsync(
                new ContentChanged
                {
                    ContentId = saved.Id,
                    Path = saved.Path,
                    Kind = command.ExpectedVersion is null ? ChangeKind.Created : ChangeKind.Updated,
                    Version = saved.Version,
                    SubjectId = access.Actor.SubjectId,
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        return saved;
    }

    // Returns the owner the server stores: the actor on create, the stored owner on update. A value of the client is never used.
    // KeepReview: the stored item is in review and the save is by an actor who may edit all content; the status stays.
    private async ValueTask<(string? Owner, bool KeepReview)> AuthorizeAsync(
        SaveContent command,
        CommandAccess access,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var item = command.Item;
        var update = command.ExpectedVersion is not null;
        var editAny = await access.HasAsync(CmsRight.EditAny, ct).ConfigureAwait(false);
        if (!update)
        {
            await access.RequireAsync(CmsRight.CreateDraft, ct).ConfigureAwait(false);
        }
        else if (!editAny)
        {
            await access.RequireAsync(CmsRight.EditOwn, ct).ConfigureAwait(false);
        }

        if (!editAny)
        {
            RefuseSectionFile(item.Path);
            RefuseReservedKeys(item.Metadata);
            if (configuration?.Current.ReviewRequired == true)
            {
                // With the review step on, only the review commands publish or set the status for such an actor.
                RefuseStatusKey(item.Metadata);
                if (!item.Draft)
                {
                    throw CommandAccess.Denied(CmsRight.Publish);
                }
            }
        }

        // The exact-path lookup decides. On a case-insensitive file system another spelling can hit an existing file
        // that this lookup does not find; such an update never reaches the store.
        var existing = update || !editAny ? await store.GetAsync(item.Path, ct).ConfigureAwait(false) : null;
        if (!update)
        {
            if (existing is not null)
            {
                throw CommandAccess.Denied();
            }

            if (!item.Draft)
            {
                await access.RequireAsync(CmsRight.Publish, ct).ConfigureAwait(false);
            }

            return (access.Actor.SubjectId, false);
        }

        if (existing is null)
        {
            throw editAny ? new ContentNotFoundException(item.Path) : CommandAccess.Denied();
        }

        if (!editAny && !(existing.Draft && existing.OwnerId == access.Actor.SubjectId))
        {
            throw CommandAccess.Denied(CmsRight.EditAny);
        }

        var inReview = ReviewRules.IsInReview(existing);
        if (!editAny && inReview)
        {
            throw CommandAccess.Denied(CmsRight.EditAny);
        }

        if (!item.Draft && existing.Draft)
        {
            await access.RequireAsync(CmsRight.Publish, ct).ConfigureAwait(false);
        }

        return (existing.OwnerId, inReview && item.Draft && !ReviewRules.HasReviewStatus(item.Metadata));
    }

    private static void RefuseStatusKey(IReadOnlyDictionary<string, object?> metadata)
    {
        if (metadata.Keys.Contains(ReviewRules.StatusKey, StringComparer.OrdinalIgnoreCase))
        {
            throw CommandAccess.Denied(CmsRight.EditAny);
        }
    }

    private static void RefuseSectionFile(ContentPath path)
    {
        var name = path.Value[(path.Value.LastIndexOf('/', StringComparison.Ordinal) + 1)..];
        if (string.Equals(name, "_index.md", StringComparison.OrdinalIgnoreCase))
        {
            throw CommandAccess.Denied(CmsRight.EditAny);
        }
    }

    private static void RefuseReservedKeys(IReadOnlyDictionary<string, object?> metadata)
    {
        foreach (var key in metadata.Keys)
        {
            if (ReservedKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
            {
                throw CommandAccess.Denied(CmsRight.EditAny);
            }
        }
    }
}
