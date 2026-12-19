namespace NetEvolve.ForgeCMS.Messaging;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.Pulse.Extensibility;
using NetEvolve.Pulse.Extensibility.Attributes;

[PulseHandler]
internal sealed class RejectContentHandler(
    IContentStore store,
    IMediator mediator,
    IContentRouteIndex index,
    ILogger<RejectContentHandler> logger,
    ICmsAuthorizer? authorizer = null,
    ICurrentActorService? actors = null,
    IContentDiagnosticsSink? sink = null
) : ICommandHandler<RejectContent, ContentItem>
{
    public async Task<ContentItem> HandleAsync(RejectContent command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var access = await CommandAccess.ResolveAsync(authorizer, actors, cancellationToken).ConfigureAwait(false);
        await access.RequireAsync(CmsRight.EditAny, cancellationToken).ConfigureAwait(false);
        var existing = await store.GetAsync(command.Path, cancellationToken).ConfigureAwait(false)
            ?? throw new ContentNotFoundException(command.Path);
        ReviewRules.CheckVersion(existing, command.ExpectedVersion);
        if (!ReviewRules.IsInReview(existing))
        {
            throw ReviewRules.Invalid();
        }

        return await ReviewRules
            .SaveAsync(
                store,
                mediator,
                index,
                sink,
                logger,
                existing with
                {
                    Metadata = ReviewRules.With(existing.Metadata, null, false),
                },
                command.ExpectedVersion,
                access.Actor.SubjectId,
                cancellationToken
            )
            .ConfigureAwait(false);
    }
}
