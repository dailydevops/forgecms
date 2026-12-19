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
internal sealed class DeleteContentHandler(
    IContentStore store,
    IMediator mediator,
    IContentRouteIndex index,
    ILogger<DeleteContentHandler> logger,
    ICmsAuthorizer? authorizer = null,
    ICurrentActorService? actors = null,
    IContentDiagnosticsSink? sink = null
) : ICommandHandler<DeleteContent, Void>
{
    public async Task<Void> HandleAsync(DeleteContent command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var access = await CommandAccess.ResolveAsync(authorizer, actors, cancellationToken).ConfigureAwait(false);
        var deleteAny = await access.HasAsync(CmsRight.DeleteContent, cancellationToken).ConfigureAwait(false);
        if (!deleteAny)
        {
            await access.RequireAsync(CmsRight.EditOwn, cancellationToken).ConfigureAwait(false);
        }

        // The store delete returns nothing, so read the id first. A missing item makes DeleteAsync throw.
        var existing = await store.GetAsync(command.Path, cancellationToken).ConfigureAwait(false);
        if (!deleteAny && !(existing is { Draft: true } && existing.OwnerId == access.Actor.SubjectId))
        {
            throw CommandAccess.Denied(CmsRight.DeleteContent);
        }

        await store.DeleteAsync(command.Path, command.ExpectedVersion, cancellationToken).ConfigureAwait(false);
        // The event promises that the route index reflects the change.
        await RouteIndexRefresh.RunAsync(index, sink, logger, command.Path, cancellationToken).ConfigureAwait(false);
        await mediator
            .PublishAsync(
                new ContentChanged
                {
                    ContentId = existing!.Id,
                    Path = command.Path,
                    Kind = ChangeKind.Deleted,
                    SubjectId = access.Actor.SubjectId,
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        return Void.Completed;
    }
}
