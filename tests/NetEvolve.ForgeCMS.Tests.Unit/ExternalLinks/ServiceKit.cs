namespace NetEvolve.ForgeCMS.Tests.Unit.ExternalLinks;

using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.ExternalLinks;

/// <summary>An enabled link check service wired to a loopback server through the internal transport seam.</summary>
internal sealed class ServiceKit : IDisposable
{
    private readonly LoopbackServer _server;
    private int _factoryCalls;

    internal ServiceKit(
        Func<RecordedRequest, string?> respond,
        Action<ExternalLinkCheckOptions>? configure = null,
        Func<string, IPAddress[]>? resolve = null,
        bool startLoop = false
    )
    {
        _server = new LoopbackServer(respond);
        var options = new ExternalLinkCheckOptions { Enabled = true, MinHostInterval = TimeSpan.FromSeconds(0.25) };
        configure?.Invoke(options);
        Transport = _server.CreateTransport(Time, resolve, Resolved.Add);
        Service = new ExternalLinkCheckService(Sink, options, Time, NullLogger.Instance, () =>
        {
            _ = Interlocked.Increment(ref _factoryCalls);
            return Transport;
        });
        if (startLoop)
        {
            _ = Service.StartAsync(CancellationToken.None);
        }
    }

    internal FakeTimeProvider Time { get; } = new CalmTimeProvider();

    internal RecordingSink Sink { get; } = new();

    internal List<string> Resolved { get; } = [];

    internal LinkTransport Transport { get; }

    internal ExternalLinkCheckService Service { get; }

    internal int FactoryCalls => Volatile.Read(ref _factoryCalls);

    internal IReadOnlyCollection<RecordedRequest> Requests => _server.Requests;

    internal static ExternalLinkOccurrence Link(string url, string path = "pages/a.md", int line = 3) =>
        new(path, url, line);

    /// <summary>Hands over the links and runs one check, driving the fake clock.</summary>
    internal async Task RunAsync(CancellationToken ct, params ExternalLinkOccurrence[] links)
    {
        ct.ThrowIfCancellationRequested();
        Service.Update(links);
        await ProbeHarness.DriveAsync(() => Service.RunAsync(Transport, ct), Time, TimeSpan.FromSeconds(0.25), ct);
    }

    public void Dispose()
    {
        Service.Dispose();
        _server.Dispose();
    }

    /// <summary>
    /// A fake clock that never fires the production time limits. They would otherwise fire when the machine is slow,
    /// because the driver advances the clock every few milliseconds of real time: the limits are cancellation
    /// timers (connect 5 s, hop 10 s, link 20 s), and every timer longer than one second never fires either. The
    /// short budget waits (delays up to 0.25 s) stay driven by the fake clock.
    /// </summary>
    private sealed class CalmTimeProvider : FakeTimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            new CalmTimer(
                state is CancellationTokenSource,
                base.CreateTimer(callback, state, Calm(state is CancellationTokenSource, dueTime), period)
            );

        private static TimeSpan Calm(bool limit, TimeSpan dueTime) =>
            limit || dueTime > TimeSpan.FromSeconds(1) ? Timeout.InfiniteTimeSpan : dueTime;

        private sealed class CalmTimer(bool limit, ITimer inner) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => inner.Change(Calm(limit, dueTime), period);

            public void Dispose() => inner.Dispose();

            public ValueTask DisposeAsync() => inner.DisposeAsync();
        }
    }
}
