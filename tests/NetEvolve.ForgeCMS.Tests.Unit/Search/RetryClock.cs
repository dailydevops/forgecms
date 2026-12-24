namespace NetEvolve.ForgeCMS.Tests.Unit.Search;

using Microsoft.Extensions.Time.Testing;

/// <summary>
/// A controllable clock that counts the timers created and fired, so a test knows when the indexer waits for its
/// retry and whether a wait ended, without real waiting.
/// </summary>
internal sealed class RetryClock(DateTimeOffset start) : FakeTimeProvider(start)
{
    private readonly object _gate = new();
    private readonly List<(int Count, TaskCompletionSource Reached)> _waiters = [];
    private int _created;
    private int _fired;

    /// <summary>Gets the number of timers that have fired so far.</summary>
    public int Fired
    {
        get
        {
            lock (_gate)
            {
                return _fired;
            }
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(
            s =>
            {
                lock (_gate)
                {
                    _fired++;
                }

                callback(s);
            },
            state,
            dueTime,
            period
        );
        lock (_gate)
        {
            _created++;
            foreach (var (count, reached) in _waiters.Where(w => w.Count <= _created))
            {
                _ = reached.TrySetResult();
            }
        }

        return timer;
    }

    /// <summary>Waits until at least <paramref name="count"/> timers were created (the guard only ends a failing test).</summary>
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

        return reached.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
    }
}
