namespace NetEvolve.ForgeCMS.Tests.Unit.ExternalLinks;

using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.ExternalLinks;

public class HostBudgetTests
{
    [Test]
    public async Task AtMostFiftyRequestsPerHost_AreReserved_AndOtherHostsAreUnaffected(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var budget = new HostBudget(new FakeTimeProvider(), TimeSpan.Zero, HostBudget.MaxRequestsPerHost);
        var granted = 0;

        for (var i = 0; i < 60; i++)
        {
            if (await budget.ReserveAsync("a.test", ct))
            {
                granted++;
            }
        }

        _ = await Assert.That(granted).IsEqualTo(50);
        _ = await Assert.That(await budget.ReserveAsync("b.test", ct)).IsTrue();
    }

    [Test]
    public async Task TwoRequestsToOneHost_AreSpacedByTheMinimumInterval(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var time = new FakeTimeProvider();
        var budget = new HostBudget(time, TimeSpan.FromSeconds(2), 50);

        _ = await budget.ReserveAsync("a.test", ct);
        var second = budget.ReserveAsync("a.test", ct).AsTask();
        await Task.Delay(50, ct);
        var before = second.IsCompleted;
        time.Advance(TimeSpan.FromSeconds(2));
        var granted = await second;

        _ = await Assert.That(before).IsFalse();
        _ = await Assert.That(granted).IsTrue();
    }

    [Test]
    [Arguments(0)]
    [Arguments(30)]
    [Arguments(60)]
    public async Task RetryAfterUpToSixtySeconds_IsWaitedFor(int seconds, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var time = new FakeTimeProvider();
        var budget = new HostBudget(time, TimeSpan.Zero, 50);

        budget.Throttled("a.test", TimeSpan.FromSeconds(seconds));
        var next = budget.ReserveAsync("a.test", ct).AsTask();
        await Task.Delay(50, ct);
        var waiting = !next.IsCompleted;
        time.Advance(TimeSpan.FromSeconds(seconds));
        var granted = await next;

        _ = await Assert.That(waiting).IsEqualTo(seconds > 0);
        _ = await Assert.That(granted).IsTrue();
    }

    [Test]
    [Arguments(61)]
    [Arguments(3600)]
    public async Task RetryAfterBeyondSixtySeconds_SkipsTheRestOfTheHost(int seconds, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var budget = new HostBudget(new FakeTimeProvider(), TimeSpan.Zero, 50);

        budget.Throttled("a.test", TimeSpan.FromSeconds(seconds));

        _ = await Assert.That(await budget.ReserveAsync("a.test", ct)).IsFalse();
        _ = await Assert.That(await budget.ReserveAsync("b.test", ct)).IsTrue();
    }

    [Test]
    public async Task ThrottlingWithoutRetryAfter_SkipsTheRestOfTheHost(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var budget = new HostBudget(new FakeTimeProvider(), TimeSpan.Zero, 50);

        budget.Throttled("a.test", null);

        _ = await Assert.That(await budget.ReserveAsync("a.test", ct)).IsFalse();
    }
}
