namespace NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

public class ColdStartTests
{
    [Test]
    public async Task EnsureAsync_RunsWarmUpOnceForAllCallers(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var coldStart = new ColdStart(TimeSpan.FromSeconds(30));
        var runs = 0;
        Task WarmUp(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            _ = Interlocked.Increment(ref runs);
            return Task.CompletedTask;
        }

        await coldStart.EnsureAsync(WarmUp, cancellationToken);
        await coldStart.EnsureAsync(WarmUp, cancellationToken);

        _ = await Assert.That(runs).IsEqualTo(1);
    }

    [Test]
    public async Task EnsureAsync_ExceedingBudget_ThrowsTimeoutAndCachesFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var coldStart = new ColdStart(TimeSpan.FromMilliseconds(50));
        var runs = 0;
        async Task Hang(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            _ = Interlocked.Increment(ref runs);
            await Task.Delay(Timeout.Infinite, token);
        }

        _ = await Assert.ThrowsAsync<TimeoutException>(() => coldStart.EnsureAsync(Hang, cancellationToken));
        _ = await Assert.ThrowsAsync<TimeoutException>(() => coldStart.EnsureAsync(Hang, cancellationToken));

        _ = await Assert.That(runs).IsEqualTo(1);
    }

    [Test]
    public async Task EnsureAsync_CallerCancellation_DoesNotCancelTheSharedWarmUp(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var coldStart = new ColdStart(TimeSpan.FromSeconds(30));
        using var release = new SemaphoreSlim(0, 1);
        Task Blocked(CancellationToken token) => release.WaitAsync(token);
        var first = coldStart.EnsureAsync(Blocked, cancellationToken);
        using var cancelled = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));

        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => coldStart.EnsureAsync(Blocked, cancelled.Token));
        _ = release.Release();
        await first;

        _ = await Assert.That(first.IsCompletedSuccessfully).IsTrue();
    }
}
