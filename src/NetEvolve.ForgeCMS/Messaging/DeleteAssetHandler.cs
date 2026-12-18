namespace NetEvolve.ForgeCMS.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;
using NetEvolve.Pulse.Extensibility.Attributes;

[PulseHandler]
internal sealed class DeleteAssetHandler(
    IAssetStore store,
    IMediator mediator,
    ICmsAuthorizer? authorizer = null,
    ICurrentActorService? actors = null
) : ICommandHandler<DeleteAsset, Void>
{
    public async Task<Void> HandleAsync(DeleteAsset command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var access = await CommandAccess.ResolveAsync(authorizer, actors, cancellationToken).ConfigureAwait(false);
        await access.RequireAsync(CmsRight.DeleteAsset, cancellationToken).ConfigureAwait(false);

        // The store delete returns nothing, so read the id first. A missing asset makes DeleteAsync throw.
        var existing = await store.GetAsync(command.Path, cancellationToken).ConfigureAwait(false);
        await store.DeleteAsync(command.Path, command.ExpectedVersion, cancellationToken).ConfigureAwait(false);
        await mediator
            .PublishAsync(
                new AssetChanged
                {
                    AssetId = existing!.Info.Id,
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
