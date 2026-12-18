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

    internal FakeTimeProvider Time { get; } = new();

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
}
