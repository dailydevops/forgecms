namespace NetEvolve.ForgeCMS.Publishing;

using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

/// <summary>Wakes the <see cref="PublishingScheduler"/> when content changed: the change may have scheduled a page.</summary>
internal sealed class PublishingWakeHandler(PublishingScheduler scheduler) : IEventHandler<ContentChanged>
{
    public Task HandleAsync(ContentChanged message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        scheduler.Wake();
        return Task.CompletedTask;
    }
}
