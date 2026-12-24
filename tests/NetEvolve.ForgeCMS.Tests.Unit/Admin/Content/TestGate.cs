namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

/// <summary>A latch: everything that calls <see cref="WaitAsync"/> waits until <see cref="Open"/> was called once.</summary>
public sealed class TestGate : IDisposable
{
    private readonly SemaphoreSlim _semaphore = new(0);

    public async Task WaitAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await _semaphore.WaitAsync(ct).ConfigureAwait(false);
        _ = _semaphore.Release(); // let the next waiter pass too
    }

    public void Open() => _ = _semaphore.Release();

    public void Dispose() => _semaphore.Dispose();
}
