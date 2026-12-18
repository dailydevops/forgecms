namespace NetEvolve.ForgeCMS.Tests.Unit.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

public sealed class ThrowingContentChangedHandler : IEventHandler<ContentChanged>
{
    public Task HandleAsync(ContentChanged message, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("synthetic handler failure");
}
