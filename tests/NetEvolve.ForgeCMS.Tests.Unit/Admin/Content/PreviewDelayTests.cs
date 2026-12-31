namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Admin.Content;

public class PreviewDelayTests
{
    [Test]
    public Task DelayAsync_NullProvider_UsesSystemClockAndCompletes(CancellationToken ct) =>
        PreviewDelay.DelayAsync(TimeSpan.Zero, null, ct);

    [Test]
    public async Task DelayAsync_FakeProvider_CompletesOnlyAfterAdvance(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var time = new FakeTimeProvider();
        var task = PreviewDelay.DelayAsync(TimeSpan.FromMilliseconds(300), time, ct);

        _ = await Assert.That(task.IsCompleted).IsFalse();
        time.Advance(TimeSpan.FromMilliseconds(300));
        await task.WaitAsync(ct);
        _ = await Assert.That(task.IsCompletedSuccessfully).IsTrue();
    }

    [Test]
    public async Task DelayAsync_CancelledToken_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await PreviewDelay.DelayAsync(TimeSpan.FromSeconds(1), new FakeTimeProvider(), cts.Token))
            .Throws<OperationCanceledException>();
    }
}
