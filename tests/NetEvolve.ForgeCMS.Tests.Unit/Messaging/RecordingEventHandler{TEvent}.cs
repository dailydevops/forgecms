namespace NetEvolve.ForgeCMS.Tests.Unit.Messaging;

using NetEvolve.Pulse.Extensibility;

internal sealed class RecordingEventHandler<TEvent> : IEventHandler<TEvent>
    where TEvent : IEvent
{
    public List<TEvent> Events { get; } = [];

    public Task HandleAsync(TEvent message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Events.Add(message);
        return Task.CompletedTask;
    }
}
