namespace NetEvolve.ForgeCMS.Tests.Unit.Search;

using Microsoft.Extensions.Time.Testing;

/// <summary>
/// A controllable clock that counts the timers created and fired, so a test knows when the indexer waits for its
/// retry and whether a wait ended, without real waiting.
/// </summary>
internal class RetryClock(DateTimeOffset start) : FakeTimeProvider(start)
{
    private readonly object _gate = new();
    private readonly List<(Func<bool> Done, TaskCompletionSource Reached)> _waiters = [];
    private readonly List<TimeSpan> _created = [];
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

    /// <summary>Gets the number of timers that have been created so far.</summary>
    public int Created
    {
        get
        {
            lock (_gate)
            {
                return _created.Count;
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
            _created.Add(dueTime);
            foreach (var (_, reached) in _waiters.Where(w => w.Done()))
            {
                _ = reached.TrySetResult();
            }
        }

        return timer;
    }

    /// <summary>Waits until at least <paramref name="count"/> timers were created (the guard only ends a failing test).</summary>
    /// <param name="count">The number of timers.</param>
    /// <param name="ct">The cancellation token.</param>
    public Task WaitForTimersAsync(int count, CancellationToken ct) => WaitAsync(() => _created.Count >= count, ct);

    /// <summary>Waits until a timer with this due time was created.</summary>
    /// <param name="dueTime">The due time of the timer.</param>
    /// <param name="ct">The cancellation token.</param>
    public Task WaitForTimerAsync(TimeSpan dueTime, CancellationToken ct) =>
        WaitAsync(() => _created.Contains(dueTime), ct);

    // done is only called under _gate.
    private Task WaitAsync(Func<bool> done, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        TaskCompletionSource reached;
        lock (_gate)
        {
            if (done())
            {
                return Task.CompletedTask;
            }

            reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((done, reached));
        }

        return reached.Task.WaitAsync(Hang.Guard, ct);
    }
}
