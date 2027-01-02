namespace NetEvolve.ForgeCMS.Tests.Unit.ExternalLinks;

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.ExternalLinks;
using NetEvolve.ForgeCMS.Tests.Unit.Search;

public class HostedLifecycleTests
{
    /// <summary>A service whose connector never connects: it signals the request and waits for its cancellation.</summary>
    private sealed class Probe
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _created;
        private int _cancelled;
        private int _resolved;

        internal Probe(bool enabled = true) =>
            Service = new ExternalLinkCheckService(
                Sink,
                new ExternalLinkCheckOptions { Enabled = enabled },
                Time,
                NullLogger.Instance,
                () =>
                {
                    _ = Interlocked.Increment(ref _created);
                    return new LinkTransport(
                        Time,
                        (_, _) =>
                        {
                            _ = Interlocked.Increment(ref _resolved);
                            return ValueTask.FromResult<IPAddress[]>([LoopbackServer.PublicAddress]);
                        },
                        async (_, _, ct) =>
                        {
                            _ = _entered.TrySetResult();
                            try
                            {
                                await Task.Delay(Timeout.Infinite, ct);
                            }
                            catch (OperationCanceledException)
                            {
                                _ = Interlocked.Increment(ref _cancelled);
                                _ = _stopped.TrySetResult();
                                throw;
                            }

                            return Stream.Null;
                        }
                    );
                }
            );

        internal RetryClock Time { get; } = new(new DateTimeOffset(2027, 5, 1, 8, 0, 0, TimeSpan.Zero));

        internal RecordingSink Sink { get; } = new();

        internal ExternalLinkCheckService Service { get; }

        internal int Created => Volatile.Read(ref _created);

        internal int Cancelled => Volatile.Read(ref _cancelled);

        internal int Resolved => Volatile.Read(ref _resolved);

        internal Task Entered => _entered.Task.WaitAsync(Hang.Guard);

        internal Task Stopped => _stopped.Task.WaitAsync(Hang.Guard);
    }

    private static readonly ExternalLinkOccurrence[] Links = [ServiceKit.Link("http://example.test/a")];

    [Test]
    public async Task AddForgeExternalLinks_RegistersOneHostedService_ThatIsTheSinkToo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var services = new ServiceCollection().AddLogging();
        _ = services.AddSingleton<IContentDiagnosticsSink>(new RecordingSink());
        _ = services.AddOptions<ForgeCmsOptions>();
        _ = services.AddForgeExternalLinks().AddForgeExternalLinks();
        await using var provider = services.BuildServiceProvider();

        var hosted = provider.GetServices<IHostedService>().OfType<ExternalLinkCheckService>().ToList();

        _ = await Assert.That(hosted.Count).IsEqualTo(1);
        _ = await Assert.That(provider.GetRequiredService<IExternalLinkSink>()).IsSameReferenceAs(hosted[0]);
    }

    [Test]
    public async Task Start_ReturnsAtOnce_AndNothingRunsBeforeTheFirstHandover(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var probe = new Probe();

        await probe.Service.StartAsync(ct);
        probe.Time.Advance(TimeSpan.FromDays(1));
        // The host may enter the loop a moment after StartAsync has returned.
        await Hang.UntilAsync(() => probe.Service.Completion is not null, ct);

        _ = await Assert.That(probe.Created).IsEqualTo(0);
        _ = await Assert.That(probe.Resolved).IsEqualTo(0);
        _ = await Assert.That(probe.Service.Completion!.IsCompleted).IsFalse();
        await probe.Service.StopAsync(ct);
    }

    [Test]
    public async Task StopWithARequestInFlight_CancelsItAndEndsTheLoop(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var probe = new Probe();
        await probe.Service.StartAsync(ct);
        probe.Service.Update(Links);
        await probe.Entered;

        await probe.Service.StopAsync(ct);
        await probe.Stopped;

        _ = await Assert.That(probe.Service.Completion!.IsCompletedSuccessfully).IsTrue();
        _ = await Assert.That(probe.Cancelled).IsEqualTo(1);
        _ = await Assert.That(probe.Created).IsEqualTo(1);
    }

    [Test]
    public async Task StopWhileTheLoopSleeps_EndsTheTimer(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var probe = new Probe();
        await probe.Service.StartAsync(ct);
        probe.Service.Update([ServiceKit.Link("http://10.0.0.1/a")]);
        // The blocked link needs no request, so the only timer is the pause after the first run.
        await probe.Time.WaitForTimersAsync(1, ct);
        _ = await Assert.That(probe.Sink.Calls).IsEqualTo(2);

        await probe.Service.StopAsync(ct);

        _ = await Assert.That(probe.Service.Completion!.IsCompletedSuccessfully).IsTrue();
    }

    [Test]
    public async Task AHandoverBeforeTheStart_IsCheckedAtTheStart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var probe = new Probe();
        probe.Service.Update(Links);

        await probe.Service.StartAsync(ct);
        await probe.Entered;

        _ = await Assert.That(probe.Created).IsEqualTo(1);
        await probe.Service.StopAsync(ct);
    }

    [Test]
    public async Task AHandoverAfterTheStop_IsSafe_AndStartsNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var probe = new Probe();
        await probe.Service.StartAsync(ct);
        await probe.Service.StopAsync(ct);

        probe.Service.Update(Links);
        probe.Time.Advance(TimeSpan.FromDays(1));

        // The loop has ended, so nothing is left that could start a check.
        _ = await Assert.That(probe.Service.ExecuteTask!.IsCompleted).IsTrue();
        _ = await Assert.That(probe.Created).IsEqualTo(0);
        _ = await Assert.That(probe.Resolved).IsEqualTo(0);
    }

    [Test]
    public async Task Disabled_StartAndStopDoNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var probe = new Probe(enabled: false);

        await probe.Service.StartAsync(ct);
        probe.Service.Update(Links);
        probe.Time.Advance(TimeSpan.FromDays(1));
        // No loop was started at all, so there is nothing to wait for.
        _ = await Assert.That(probe.Service.ExecuteTask).IsNull();
        await probe.Service.StopAsync(ct);

        _ = await Assert.That(probe.Service.Completion).IsNull();
        _ = await Assert.That(probe.Created).IsEqualTo(0);
        _ = await Assert.That(probe.Resolved).IsEqualTo(0);
        _ = await Assert.That(probe.Sink.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task DoubleStartAndDoubleStop_RunOneLoopAndDoNotFail(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var probe = new Probe();

        await probe.Service.StartAsync(ct);
        await probe.Service.StartAsync(ct);
        probe.Service.Update(Links);
        await probe.Entered;
        await probe.Service.StopAsync(ct);
        await probe.Service.StopAsync(ct);
        await probe.Service.StartAsync(ct);
        await probe.Stopped;

        _ = await Assert.That(probe.Created).IsEqualTo(1);
        _ = await Assert.That(probe.Cancelled).IsEqualTo(1);
    }

    [Test]
    public async Task AFailingConnectorFactory_NeverFailsTheStart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var service = new ExternalLinkCheckService(
            new RecordingSink(),
            new ExternalLinkCheckOptions { Enabled = true },
            new FakeTimeProvider(),
            NullLogger.Instance,
            () => throw new InvalidOperationException("boom")
        );
        service.Update(Links);

        await service.StartAsync(ct);
        await service.ExecuteTask!.WaitAsync(Hang.Guard, ct);
        await service.StopAsync(ct);

        _ = await Assert.That(service.Completion!.IsCompletedSuccessfully).IsTrue();
    }
}
