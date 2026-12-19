namespace NetEvolve.ForgeCMS.Tests.Unit.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Diagnostics;

public class LinkCheckerStateTests
{
    private static ContentLinkChecker NewChecker(GatedScopes scopes, TimeSpan? debounce = null) =>
        new(
            scopes,
            new ContentDiagnosticsCollector(NullLogger<ContentDiagnosticsCollector>.Instance),
            NullLogger<ContentLinkChecker>.Instance
        )
        {
            Debounce = debounce ?? TimeSpan.FromHours(1),
        };

    private static async Task WaitForAsync(Func<bool> condition, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var until = DateTime.UtcNow.AddSeconds(15);
        while (!condition() && DateTime.UtcNow < until)
        {
            await Task.Delay(5, ct);
        }
    }

    [Test]
    public async Task Request_WhileIdle_IsRequested_AndWhilePassing_IsRemembered_AndPassEndsInTheFollowingState(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var scopes = new GatedScopes();
        using var checker = NewChecker(scopes);
        _ = await Assert.That(checker.State).IsEqualTo(LinkCheckState.Idle);

        checker.Request();
        _ = await Assert.That(checker.State).IsEqualTo(LinkCheckState.Requested);

        var pass = Task.Run(() => checker.RunAsync(ct), ct);
        await scopes.Entered.Task.WaitAsync(ct);
        _ = await Assert.That(checker.State).IsEqualTo(LinkCheckState.Passing);

        checker.Request();
        _ = await Assert.That(checker.State).IsEqualTo(LinkCheckState.Passing | LinkCheckState.Requested);

        scopes.Gate.Set();
        await pass;
        _ = await Assert.That(checker.State).IsEqualTo(LinkCheckState.Requested);
    }

    [Test]
    public async Task PassEnd_WithoutAPendingRequest_IsIdle(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var scopes = new GatedScopes();
        scopes.Gate.Set();
        using var checker = NewChecker(scopes);

        await checker.RunAsync(ct);

        _ = await Assert.That(checker.State).IsEqualTo(LinkCheckState.Idle);
    }

    [Test]
    public async Task CancelledPass_LeavesNoStuckState_AndKeepsAPendingRequest(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var scopes = new GatedScopes();
        using var checker = NewChecker(scopes);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);

        var pass = Task.Run(() => checker.RunAsync(cancel.Token), ct);
        await scopes.Entered.Task.WaitAsync(ct);
        checker.Request();
        await cancel.CancelAsync();
        scopes.Gate.Set();
        try
        {
            await pass;
        }
        catch (OperationCanceledException)
        {
            // Expected: the pass was cancelled.
        }

        _ = await Assert.That(checker.State).IsEqualTo(LinkCheckState.Requested);
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await checker.RunAsync(new CancellationToken(true))
        );
        _ = await Assert.That(checker.State).IsEqualTo(LinkCheckState.Requested);
    }

    [Test]
    public async Task FailedPass_LeavesNoStuckState(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var scopes = new GatedScopes { Fail = true };
        scopes.Gate.Set();
        using var checker = NewChecker(scopes);

        _ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await checker.RunAsync(ct));

        _ = await Assert.That(checker.State).IsEqualTo(LinkCheckState.Idle);
    }

    [Test]
    public async Task TheLoop_RunsAnotherPass_ForARequestDuringAPass_AndEndsIdle(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var scopes = new GatedScopes();
        using var checker = NewChecker(scopes, TimeSpan.FromMilliseconds(5));

        checker.Request();
        await scopes.Entered.Task.WaitAsync(ct);
        _ = await Assert.That(checker.State).IsEqualTo(LinkCheckState.Passing);
        checker.Request();
        scopes.Gate.Set();
        await WaitForAsync(() => scopes.Passes >= 2 && checker.State == LinkCheckState.Idle, ct);

        _ = await Assert.That(scopes.Passes).IsEqualTo(2);
        _ = await Assert.That(checker.State).IsEqualTo(LinkCheckState.Idle);
    }

    [Test]
    public async Task ManyConcurrentRequests_AreNeverLost_AndTheStateNeverReadsIdleWhileOneIsPending(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var scopes = new GatedScopes();
        scopes.Gate.Set();
        using var checker = NewChecker(scopes, TimeSpan.FromMilliseconds(1));
        var idleAfterRequest = 0;

        await Task.WhenAll(
            Enumerable
                .Range(0, 8)
                .Select(_ =>
                    Task.Run(
                        () =>
                        {
                            for (var i = 0; i < 500; i++)
                            {
                                var before = scopes.Passes;
                                checker.Request();
                                // This request is not evaluated yet: the state is idle only after a pass that started after it ended.
                                if (checker.State == LinkCheckState.Idle && scopes.Passes == before)
                                {
                                    _ = Interlocked.Increment(ref idleAfterRequest);
                                }
                            }
                        },
                        ct
                    )
                )
        );
        await WaitForAsync(() => checker.State == LinkCheckState.Idle, ct);

        _ = await Assert.That(idleAfterRequest).IsEqualTo(0);
        _ = await Assert.That(checker.State).IsEqualTo(LinkCheckState.Idle);
        _ = await Assert.That(scopes.Passes).IsGreaterThan(0);
    }

    private sealed class GatedScopes : IServiceScopeFactory
    {
        private readonly ServiceProvider _provider = new ServiceCollection().BuildServiceProvider();
        private int _passes;

        public ManualResetEventSlim Gate { get; } = new();

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Fail { get; init; }

        public int Passes => Volatile.Read(ref _passes);

        public IServiceScope CreateScope()
        {
            _ = Interlocked.Increment(ref _passes);
            _ = Entered.TrySetResult();
            Gate.Wait();
            if (Fail)
            {
                throw new InvalidOperationException("synthetic failure");
            }

            return _provider.CreateScope();
        }
    }
}
