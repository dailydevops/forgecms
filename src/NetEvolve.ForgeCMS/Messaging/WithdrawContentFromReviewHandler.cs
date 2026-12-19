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
internal sealed class WithdrawContentFromReviewHandler(
    IContentStore store,
    IMediator mediator,
    IContentRouteIndex index,
    ILogger<WithdrawContentFromReviewHandler> logger,
    ISiteConfigurationProvider? configuration = null,
    ICmsAuthorizer? authorizer = null,
    ICurrentActorService? actors = null,
    IContentDiagnosticsSink? sink = null
) : ICommandHandler<WithdrawContentFromReview, ContentItem>
{
    public async Task<ContentItem> HandleAsync(WithdrawContentFromReview command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var access = await CommandAccess.ResolveAsync(authorizer, actors, cancellationToken).ConfigureAwait(false);
        var existing = await ReviewRules
            .OwnItemAsync(store, command.Path, access, cancellationToken)
            .ConfigureAwait(false);
        ReviewRules.CheckVersion(existing, command.ExpectedVersion);
        if (configuration?.Current.ReviewRequired != true || !ReviewRules.IsInReview(existing))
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
