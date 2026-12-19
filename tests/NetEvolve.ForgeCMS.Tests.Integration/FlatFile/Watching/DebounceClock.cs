namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.Time.Testing;

/// <summary>
/// A controllable clock that also counts the timers created for one interval, so a test knows when the watcher
/// waits for the debounce and advances the clock exactly then, without real waiting.
/// </summary>
internal sealed class DebounceClock(TimeSpan interval) : FakeTimeProvider
{
    private readonly object _gate = new();
    private readonly List<(int Count, TaskCompletionSource Reached)> _waiters = [];
    private int _created;

    /// <summary>Gets the number of timers created for the debounce interval so far.</summary>
    public int Created
    {
        get
        {
            lock (_gate)
            {
                return _created;
            }
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        if (dueTime == interval)
        {
            lock (_gate)
            {
                _created++;
                foreach (var (count, reached) in _waiters.Where(w => w.Count <= _created))
                {
                    _ = reached.TrySetResult();
                }
            }
        }

        return timer;
    }

    /// <summary>Waits until at least <paramref name="count"/> debounce timers were created (the guard only ends a failing test).</summary>
    /// <param name="count">The number of timers.</param>
    /// <param name="ct">The cancellation token.</param>
    public Task WaitForTimersAsync(int count, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        TaskCompletionSource reached;
        lock (_gate)
        {
            if (_created >= count)
            {
                return Task.CompletedTask;
            }

            reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((count, reached));
        }

        return reached.Task.WaitAsync(WatcherHarness.Timeout, ct);
    }

    /// <summary>Advances the clock by the debounce interval, which ends the wait of the watcher.</summary>
    public void AdvanceInterval() => Advance(interval);
}
