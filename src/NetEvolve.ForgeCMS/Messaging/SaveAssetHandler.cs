namespace NetEvolve.ForgeCMS.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Uploads;
using NetEvolve.Pulse.Extensibility;
using NetEvolve.Pulse.Extensibility.Attributes;

[PulseHandler]
internal sealed class SaveAssetHandler(
    IAssetStore store,
    IMediator mediator,
    UploadValidator validator,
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

        // The upload right only creates new assets; replacing one needs the edit-any right. Decided before any write.
        var editAny = await access.HasAsync(CmsRight.EditAny, cancellationToken).ConfigureAwait(false);
        if (
            !editAny
            && (
                command.ExpectedVersion is not null
                || await store.GetAsync(command.Path, cancellationToken).ConfigureAwait(false) is not null
            )
        )
        {
            throw CommandAccess.Denied(CmsRight.EditAny);
        }

        // Every caller passes the content check; the client's claimed content type is ignored.
        var upload = await validator
            .ValidateAsync(command.Path, command.Content, cancellationToken)
            .ConfigureAwait(false);

        AssetInfo saved;
        try
        {
            using var verified = upload.OpenRead();
            saved = await store
                .SaveAsync(command.Path, verified, upload.ContentType, command.ExpectedVersion, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (AssetConflictException) when (!editAny)
        {
            // The exact-path lookup found nothing, but the store hit an existing asset in another spelling (case-insensitive
            // file system). The store refuses to create over it; answer like for any other replacement, without revealing it.
            throw CommandAccess.Denied(CmsRight.EditAny);
        }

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
