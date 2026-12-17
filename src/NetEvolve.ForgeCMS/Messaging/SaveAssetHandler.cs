namespace NetEvolve.ForgeCMS.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;
using NetEvolve.Pulse.Extensibility.Attributes;

[PulseHandler]
internal sealed class SaveAssetHandler(IAssetStore store, IMediator mediator) : ICommandHandler<SaveAsset, AssetInfo>
{
    public async Task<AssetInfo> HandleAsync(SaveAsset command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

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
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        return saved;
    }
}
