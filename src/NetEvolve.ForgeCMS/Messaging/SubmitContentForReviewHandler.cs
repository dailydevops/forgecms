namespace NetEvolve.ForgeCMS.Messaging;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.Pulse.Extensibility;
using NetEvolve.Pulse.Extensibility.Attributes;

[PulseHandler]
internal sealed class SubmitContentForReviewHandler(
    IContentStore store,
    IMediator mediator,
    IContentRouteIndex index,
    ILogger<SubmitContentForReviewHandler> logger,
    ISiteConfigurationProvider? configuration = null,
    ICmsAuthorizer? authorizer = null,
    ICurrentActorService? actors = null,
    IContentDiagnosticsSink? sink = null
) : ICommandHandler<SubmitContentForReview, ContentItem>
{
    public async Task<ContentItem> HandleAsync(SubmitContentForReview command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var access = await CommandAccess.ResolveAsync(authorizer, actors, cancellationToken).ConfigureAwait(false);
        var existing = await ReviewRules
            .OwnItemAsync(store, command.Path, access, cancellationToken)
            .ConfigureAwait(false);
        ReviewRules.CheckVersion(existing, command.ExpectedVersion);
        if (
            configuration?.Current.ReviewRequired != true
            || !existing.Draft
            || ReviewRules.HasReviewStatus(existing.Metadata)
        )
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
                    Metadata = ReviewRules.With(existing.Metadata, "review", false),
                },
                command.ExpectedVersion,
                access.Actor.SubjectId,
                cancellationToken
            )
            .ConfigureAwait(false);
    }
}
