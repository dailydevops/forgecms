namespace NetEvolve.ForgeCMS.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;
using NetEvolve.Pulse.Extensibility.Attributes;

[PulseHandler]
internal sealed class SaveAssetHandler(
    IAssetStore store,
    IMediator mediator,
    ICmsAuthorizer? authorizer = null,
    ICurrentActorService? actors = null
) : ICommandHandler<SaveAsset, AssetInfo>
{
    public async Task<AssetInfo> HandleAsync(SaveAsset command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var access = await CommandAccess.ResolveAsync(authorizer, actors, cancellationToken).ConfigureAwait(false);
        await access.RequireAsync(CmsRight.UploadAsset, cancellationToken).ConfigureAwait(false);

        var saved = await store
            .SaveAsync(command.Path, command.Content, command.ContentType, command.ExpectedVersion, cancellationToken)
            .ConfigureAwait(false);
        await mediator
            .PublishAsync(
                new AssetChanged
                {
                    AssetId = saved.Id,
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
}
