namespace NetEvolve.ForgeCMS.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;
using NetEvolve.Pulse.Extensibility.Attributes;

[PulseHandler]
internal sealed class DeleteContentHandler(IContentStore store, IMediator mediator)
    : ICommandHandler<DeleteContent, Void>
{
    public async Task<Void> HandleAsync(DeleteContent command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        // The store delete returns nothing, so read the id first. A missing item makes DeleteAsync throw.
        var existing = await store.GetAsync(command.Path, cancellationToken).ConfigureAwait(false);
        await store.DeleteAsync(command.Path, command.ExpectedVersion, cancellationToken).ConfigureAwait(false);
        await mediator
            .PublishAsync(
                new ContentChanged
                {
                    ContentId = existing!.Id,
                    Path = command.Path,
                    Kind = ChangeKind.Deleted,
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        return Void.Completed;
    }
}
