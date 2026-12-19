namespace NetEvolve.ForgeCMS.Messaging;

using System.Globalization;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;
using NetEvolve.Pulse.Extensibility.Attributes;

[PulseHandler]
internal sealed class ApproveContentHandler(
    IContentStore store,
    IMediator mediator,
    ICmsAuthorizer? authorizer = null,
    ICurrentActorService? actors = null,
    TimeProvider? time = null
) : ICommandHandler<ApproveContent, ContentItem>
{
    public async Task<ContentItem> HandleAsync(ApproveContent command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var access = await CommandAccess.ResolveAsync(authorizer, actors, cancellationToken).ConfigureAwait(false);
        await access.RequireAsync(CmsRight.Publish, cancellationToken).ConfigureAwait(false);
        var existing = await store.GetAsync(command.Path, cancellationToken).ConfigureAwait(false)
            ?? throw new ContentNotFoundException(command.Path);
        ReviewRules.CheckVersion(existing, command.ExpectedVersion);
        if (!ReviewRules.IsInReview(existing))
        {
            throw ReviewRules.Invalid();
        }

        var metadata = ReviewRules.With(existing.Metadata, null, true);
        if (command.PublishAt is { } at && at > (time ?? TimeProvider.System).GetUtcNow())
        {
            // The stored text is UTC to the second, a format PublishAtRules reads back.
            metadata[ReviewRules.PublishAtKey] = at.UtcDateTime.ToString(
                "yyyy-MM-dd'T'HH:mm:ss'Z'",
                CultureInfo.InvariantCulture
            );
        }

        return await ReviewRules
            .SaveAsync(
                store,
                mediator,
                existing with
                {
                    Draft = false,
                    Metadata = metadata,
                },
                command.ExpectedVersion,
                access.Actor.SubjectId,
                cancellationToken
            )
            .ConfigureAwait(false);
    }
}
