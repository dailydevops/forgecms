namespace NetEvolve.ForgeCMS.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;
using NetEvolve.Pulse.Extensibility.Attributes;

[PulseHandler]
internal sealed class SaveContentHandler(IContentStore store, IMediator mediator)
    : ICommandHandler<SaveContent, ContentItem>
{
    public async Task<ContentItem> HandleAsync(SaveContent command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var saved = await store
            .SaveAsync(command.Item, command.ExpectedVersion, cancellationToken)
            .ConfigureAwait(false);
        await mediator
            .PublishAsync(
                new ContentChanged
                {
                    ContentId = saved.Id,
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
