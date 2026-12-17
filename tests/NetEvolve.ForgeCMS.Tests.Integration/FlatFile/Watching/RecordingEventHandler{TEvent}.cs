namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using System.Collections.Concurrent;
using NetEvolve.Pulse.Extensibility;

/// <summary>Records published events and lets a test wait on a signal instead of sleeping.</summary>
internal sealed class RecordingEventHandler<TEvent> : IEventHandler<TEvent>, IDisposable
    where TEvent : IEvent
{
    private readonly ConcurrentQueue<TEvent> _events = new();
    private readonly SemaphoreSlim _added = new(0);

    public IReadOnlyList<TEvent> Events => [.. _events];

    public Task HandleAsync(TEvent message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _events.Enqueue(message);
        _ = _added.Release();
        return Task.CompletedTask;
    }

    public void Dispose() => _added.Dispose();

    /// <summary>Waits until the condition holds for the events received so far.</summary>
    public async Task<IReadOnlyList<TEvent>> WaitAsync(Func<IReadOnlyList<TEvent>, bool> condition, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        while (!condition(Events))
        {
            try
            {
                await _added.WaitAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"The expected events did not arrive. Received: {_events.Count}.");
            }
        }

        return Events;
    }
}
