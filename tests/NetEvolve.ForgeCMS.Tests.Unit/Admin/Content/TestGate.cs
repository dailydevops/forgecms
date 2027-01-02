namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

/// <summary>A latch: everything that calls <see cref="WaitAsync"/> waits until <see cref="Open"/> was called once.</summary>
public sealed class TestGate : IDisposable
{
    private readonly SemaphoreSlim _semaphore = new(0);
    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes as soon as something waits at the gate.</summary>
    public Task Entered => _entered.Task.WaitAsync(Hang.Guard);

    public async Task WaitAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _entered.TrySetResult();
        await _semaphore.WaitAsync(ct).ConfigureAwait(false);
        _ = _semaphore.Release(); // let the next waiter pass too
    }

    public void Open() => _ = _semaphore.Release();

    public void Dispose() => _semaphore.Dispose();
}
