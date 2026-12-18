namespace NetEvolve.ForgeCMS.Tests.Integration.ExternalLinks;

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.ExternalLinks;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class ExternalLinkCheckTests
{
    private static readonly SeedPage[] Pages =
    [
        new("pages/d.md", "D", "[gone](http://example.test/gone) [fine](http://example.test/fine) [local](/about)"),
        new("pages/about.md", "About", "about"),
        new("pages/draft.md", "Draft", "[never](http://draft.test/x)", StandardSite.Meta(("draft", true))),
    ];

    private static Task<RoutingHost> StartAsync(
        Action<ForgeCmsOptions>? options,
        Action<IServiceCollection>? services,
        CancellationToken ct
    ) => RoutingHost.StartAsync(StandardSite.Collections(), Pages, options, services, cancellationToken: ct);

    private static ContentLinkChecker Checker(RoutingHost host) =>
        host.Services.GetRequiredService<ContentLinkChecker>();

    [Test]
    public async Task ByDefault_TheCheckIsInert_NoNameIsResolved_AndNoDiagnosticIsAdded(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(null, null, ct);

        await Checker(host).RunAsync(ct);
        await Task.Delay(300, ct);

        var entries = host.Services.GetRequiredService<IContentDiagnostics>().GetEntries();
        _ = await Assert
            .That(
                host.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ForgeCmsOptions>>().Value.ExternalLinkCheck.Enabled
            )
            .IsFalse();
        _ = await Assert.That(entries.Any(e => e.Code.EndsWith("ExternalLink", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task WhenEnabled_APublishedLinkThatAnswers404_YieldsOneDiagnostic_AndADraftIsNeverRequested(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var resolved = new ConcurrentQueue<string>();
        using var server = new MiniServer(r => r.Contains("/gone", StringComparison.Ordinal) ? 404 : 200);
        await using var host = await StartAsync(
            o => o.ExternalLinkCheck.Enabled = true,
            services =>
            {
                _ = services.RemoveAll<ExternalLinkCheckService>();
                _ = services.AddSingleton(sp => new ExternalLinkCheckService(
                    sp.GetRequiredService<IContentDiagnosticsSink>(),
                    new ExternalLinkCheckOptions { Enabled = true, MinHostInterval = TimeSpan.FromSeconds(0.25) },
                    TimeProvider.System,
                    NullLogger.Instance,
                    () =>
                        new LinkTransport(
                            TimeProvider.System,
                            (host, _) =>
                            {
                                resolved.Enqueue(host);
                                return ValueTask.FromResult<IPAddress[]>([IPAddress.Parse("1.1.1.1")]);
                            },
                            server.ConnectAsync
                        )
                ));
            },
            ct
        );

        await Checker(host).RunAsync(ct);
        var diagnostics = host.Services.GetRequiredService<IContentDiagnostics>();
        var guard = DateTime.UtcNow.AddSeconds(30);
        while (
            !diagnostics.GetEntries("pages/d.md").Any(e => e.Code == ContentDiagnosticCodes.BrokenExternalLink)
            && DateTime.UtcNow < guard
        )
        {
            await Task.Delay(50, ct);
        }

        var broken = diagnostics.GetEntries().Where(e => e.Code == ContentDiagnosticCodes.BrokenExternalLink).ToList();
        _ = await Assert.That(broken.Count).IsEqualTo(1);
        _ = await Assert.That(broken[0].SourcePath).IsEqualTo("pages/d.md");
        _ = await Assert.That(broken[0].Message).Contains("http://example.test/gone").And.Contains("404");
        _ = await Assert.That(resolved.Distinct()).IsEquivalentTo(["example.test"]);
        _ = await Assert.That(server.Hosts.Distinct()).IsEquivalentTo(["example.test"]);
    }

    /// <summary>A minimal loopback HTTP server; every answer closes the connection.</summary>
    private sealed class MiniServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly Func<string, int> _status;

        internal MiniServer(Func<string, int> status)
        {
            _status = status;
            _listener.Start();
            _ = Task.Run(() => AcceptAsync(_stop.Token));
        }

        internal ConcurrentQueue<string> Hosts { get; } = new();

        internal async ValueTask<Stream> ConnectAsync(IPAddress address, int port, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(address);
            ArgumentOutOfRangeException.ThrowIfNegative(port);
            Socket? socket = null;
            try
            {
                socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                await socket.ConnectAsync((IPEndPoint)_listener.LocalEndpoint, ct);
                var stream = new NetworkStream(socket, ownsSocket: true);
                socket = null;
                return stream;
            }
            finally
            {
                socket?.Dispose();
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            _listener.Dispose();
            _stop.Dispose();
        }

        private async Task AcceptAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var client = await _listener.AcceptTcpClientAsync(ct);
                    _ = Task.Run(() => ServeAsync(client, ct), ct);
                }
            }
            catch (Exception) when (ct.IsCancellationRequested) { }
        }

        private async Task ServeAsync(TcpClient client, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            using var owned = client;
            try
            {
                var stream = client.GetStream();
                var head = new StringBuilder();
                var one = new byte[1];
                while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
                {
                    if (await stream.ReadAsync(one, ct) == 0)
                    {
                        return;
                    }

                    _ = head.Append((char)one[0]);
                }

                var lines = head.ToString().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
                var host = lines.First(l => l.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))[5..].Trim();
                Hosts.Enqueue(host);
                var answer = $"HTTP/1.1 {_status(lines[0])} X\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(answer), ct);
            }
            catch (Exception ex)
                when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
        }
    }
}
