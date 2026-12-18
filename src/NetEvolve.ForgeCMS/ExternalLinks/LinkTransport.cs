namespace NetEvolve.ForgeCMS.ExternalLinks;

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;

/// <summary>
/// The one HTTP client of the link check: a private handler (no <c>IHttpClientFactory</c>) that never follows
/// redirects, uses no proxy, no cookies and no credentials, validates TLS and reads no body. The address is judged in
/// the connect step: the name is resolved there, one blocked address refuses the whole host, and the connection goes to
/// a validated address. The resolver and the connector are an internal seam for tests; nothing outside the assembly
/// reaches them and there is no option for them.
/// </summary>
internal sealed class LinkTransport : IDisposable
{
    internal const string UserAgent = "ForgeCMS-LinkCheck/1.0 (+https://github.com/dailydevops/forgecms)";
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    private readonly HostResolver _resolve;
    private readonly HostConnector _connect;
    private readonly TimeProvider _time;
    private readonly HttpClient _client;
    private readonly ConcurrentDictionary<string, bool> _refused = new(StringComparer.Ordinal);

    internal LinkTransport(TimeProvider time, HostResolver? resolve = null, HostConnector? connect = null)
    {
        _time = time;
        _resolve = resolve ?? (async (host, ct) => await Dns.GetHostAddressesAsync(host, ct).ConfigureAwait(false));
        _connect = connect ?? ConnectSocketAsync;
        SocketsHttpHandler? handler = null;
        try
        {
            handler = new SocketsHttpHandler
            {
                UseProxy = false,
                AllowAutoRedirect = false,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.None,
                PreAuthenticate = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30),
                ConnectTimeout = ConnectTimeout,
                MaxResponseHeadersLength = 16,
                ConnectCallback = ConnectAsync,
            };
            _client = new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
            handler = null;
        }
        finally
        {
            handler?.Dispose();
        }
    }

    /// <summary>Sends one request and returns once the headers are in; the body is never read.</summary>
    internal async Task<HttpResponseMessage> SendAsync(HttpMethod method, Uri uri, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(method, uri)
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
        };
        _ = request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        _ = request.Headers.TryAddWithoutValidation("Accept", "*/*");
        if (method == HttpMethod.Get)
        {
            request.Headers.Range = new RangeHeaderValue(0, 0);
        }

        return await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
    }

    /// <summary>Tells whether the connect step refused the host because it resolved to an address that is not public.</summary>
    internal bool WasRefused(string host) => _refused.ContainsKey(host);

    public void Dispose() => _client.Dispose();

    private async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var host = context.DnsEndPoint.Host;
        var port = context.DnsEndPoint.Port;
        if (port is not (80 or 443))
        {
            _refused[host] = true;
            throw new SocketException((int)SocketError.AccessDenied);
        }

        using var timeout = new CancellationTokenSource(ConnectTimeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        var addresses = await _resolve(host, linked.Token).ConfigureAwait(false);
        if (addresses.Length == 0)
        {
            throw new SocketException((int)SocketError.HostNotFound);
        }

        // One blocked address in the answer refuses the whole host; the check is on the resolved address, not on the text.
        if (addresses.Any(a => !AddressPolicy.IsPublic(a)))
        {
            _refused[host] = true;
            throw new SocketException((int)SocketError.AccessDenied);
        }

        _ = _refused.TryRemove(host, out _);
        Exception? last = null;
        foreach (var address in addresses)
        {
            try
            {
                return await _connect(address, port, linked.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is SocketException or IOException)
            {
                last = ex;
            }
        }

        throw last!;
    }

    private static async ValueTask<Stream> ConnectSocketAsync(IPAddress address, int port, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Socket? socket = null;
        try
        {
            socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            await socket.ConnectAsync(new IPEndPoint(address, port), ct).ConfigureAwait(false);
            var stream = new NetworkStream(socket, ownsSocket: true);
            socket = null;
            return stream;
        }
        finally
        {
            socket?.Dispose();
        }
    }
}
