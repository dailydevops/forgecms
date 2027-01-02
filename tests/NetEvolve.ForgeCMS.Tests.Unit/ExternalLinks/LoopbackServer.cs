namespace NetEvolve.ForgeCMS.Tests.Unit.ExternalLinks;

using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using NetEvolve.ForgeCMS.ExternalLinks;

/// <summary>
/// A test server on loopback. The production rule that loopback is blocked stays as it is: the tests give the
/// transport a resolver that answers a public address and a connector that ignores it and connects here, through the
/// internal seam of <see cref="LinkTransport"/>. Nothing here sends a request to the network or resolves a real name.
/// </summary>
internal sealed class LoopbackServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<RecordedRequest, string?> _respond;
    private readonly X509Certificate2? _certificate;
    private readonly ConcurrentBag<LinkTransport> _transports = [];
    private int _connections;

    internal LoopbackServer(Func<RecordedRequest, string?> respond, X509Certificate2? certificate = null)
    {
        _respond = respond;
        _certificate = certificate;
        _listener.Start();
        // Read here: the task may start after Dispose, and the token of a disposed source cannot be read.
        var stop = _stop.Token;
        _ = Task.Run(() => AcceptAsync(stop));
    }

    internal ConcurrentQueue<RecordedRequest> Requests { get; } = new();

    internal int Connections => Volatile.Read(ref _connections);

    private IPEndPoint Endpoint => (IPEndPoint)_listener.LocalEndpoint;

    /// <summary>Builds a raw response; the reason phrase is a marker the tests look for in messages.</summary>
    internal static string Response(int status, params string[] headers) =>
        $"HTTP/1.1 {status} LEAK-REASON\r\n{string.Concat(headers.Select(h => h + "\r\n"))}Content-Length: 0\r\nConnection: close\r\n\r\n";

    internal static string Redirect(int status, string location) => Response(status, "Location: " + location);

    /// <summary>The public address the tests' resolver answers; it is never contacted, the connector ignores it.</summary>
    internal static readonly IPAddress PublicAddress = IPAddress.Parse("1.1.1.1");

    /// <summary>Creates a transport that is disposed with the server.</summary>
    internal LinkTransport CreateTransport(
        TimeProvider time,
        Func<string, IPAddress[]>? resolve = null,
        Action<string>? resolved = null
    )
    {
        var transport = new LinkTransport(
            time,
            (host, _) =>
            {
                resolved?.Invoke(host);
                return ValueTask.FromResult(resolve?.Invoke(host) ?? [PublicAddress]);
            },
            ConnectAsync
        );
        _transports.Add(transport);
        return transport;
    }

    internal LinkProbe CreateProbe(
        TimeProvider time,
        Func<string, IPAddress[]>? resolve = null,
        Action<string>? resolved = null,
        TimeSpan? minInterval = null
    ) =>
        new(
            CreateTransport(time, resolve, resolved),
            new HostBudget(time, minInterval ?? TimeSpan.Zero, HostBudget.MaxRequestsPerHost),
            time,
            TimeSpan.FromSeconds(10)
        );

    public void Dispose()
    {
        _stop.Cancel();
        foreach (var transport in _transports)
        {
            transport.Dispose();
        }

        _listener.Stop();
        _listener.Dispose();
        _stop.Dispose();
        _certificate?.Dispose();
    }

    private async ValueTask<Stream> ConnectAsync(IPAddress address, int port, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Socket? socket = null;
        try
        {
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            await socket.ConnectAsync(Endpoint, ct);
            var stream = new NetworkStream(socket, ownsSocket: true);
            socket = null;
            return stream;
        }
        finally
        {
            socket?.Dispose();
        }
    }

    private async Task AcceptAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(ct);
                _ = Task.Run(() => HandleAsync(client, ct), ct);
            }
        }
        catch (Exception) when (_stop.IsCancellationRequested) { }
    }

    private async Task HandleAsync(TcpClient client, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Interlocked.Increment(ref _connections);
        using var owned = client;
        try
        {
            if (_certificate is null)
            {
                await ServeAsync(client.GetStream(), ct);
                return;
            }

            using var ssl = new SslStream(client.GetStream());
            await ssl.AuthenticateAsServerAsync(_certificate);
            await ServeAsync(ssl, ct);
        }
        catch (Exception ex)
            when (ex
                    is IOException
                        or System.Security.Authentication.AuthenticationException
                        or SocketException
                        or OperationCanceledException
                        or ObjectDisposedException
            ) { }
    }

    private async Task ServeAsync(Stream stream, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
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
        var start = lines[0].Split(' ');
        var headers = lines
            .Skip(1)
            .Select(l => l.Split(':', 2))
            .ToDictionary(p => p[0].Trim(), p => p[1].Trim(), StringComparer.OrdinalIgnoreCase);
        var request = new RecordedRequest(start[0], start[1], headers);
        Requests.Enqueue(request);
        if (_respond(request) is not { } response)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return;
        }

        await stream.WriteAsync(Encoding.ASCII.GetBytes(response), ct);
        await stream.FlushAsync(ct);
    }
}
