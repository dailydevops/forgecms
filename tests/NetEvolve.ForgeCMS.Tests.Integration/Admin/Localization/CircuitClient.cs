namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Localization;

using System.Buffers.Binary;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

/// <summary>
/// A minimal SignalR client (BlazorPack, MessagePack framing) for the interactive Blazor circuit of the admin: it starts a circuit
/// with the components of a prerendered page, acknowledges render batches and JS calls, and collects the text of every render batch.
/// No browser is needed; render batches are searched for UTF-8 text.
/// </summary>
internal sealed partial class CircuitClient : IAsyncDisposable
{
    private const byte Separator = 0x1e;
    private readonly WebApplication _app;
    private readonly string _prefix;
    private readonly string _acceptLanguage;
    private readonly string _baseUri;
    private readonly List<byte> _pending = [];
    private WebSocket? _socket;
    private int _invocation;

    public CircuitClient(WebApplication app, string prefix, string acceptLanguage)
    {
        _app = app;
        _prefix = prefix;
        _acceptLanguage = acceptLanguage;
        _baseUri = $"http://localhost{prefix}/";
    }

    /// <summary>Gets the text of every render batch received so far.</summary>
    public StringBuilder Batches { get; } = new();

    [GeneratedRegex("<!--Blazor:(\\{.*?\\})-->")]
    private static partial Regex Marker();

    /// <summary>Loads the page like a browser, then connects and starts the circuit with the page's server components.</summary>
    public async Task StartAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var http = AdminHost.ClientFor(_app, AdminHost.RequiredRole);
        http.DefaultRequestHeaders.Add("Accept-Language", _acceptLanguage);
        var html = await http.GetStringAsync(new Uri(_prefix, UriKind.Relative), ct);
        var markers = Marker()
            .Matches(html)
            .Select(m => m.Groups[1].Value)
            .Where(m => m.Contains("\"type\":\"server\"", StringComparison.Ordinal))
            .ToArray();
        if (markers.Length == 0)
        {
            throw new InvalidOperationException("The page has no interactive component markers.");
        }

        using var negotiate = await http.PostAsync(
            new Uri($"{_prefix}/_blazor/negotiate?negotiateVersion=1", UriKind.Relative),
            null,
            ct
        );
        _ = negotiate.EnsureSuccessStatusCode();
        using var negotiated = JsonDocument.Parse(await negotiate.Content.ReadAsStringAsync(ct));
        var token = negotiated.RootElement.TryGetProperty("connectionToken", out var t)
            ? t.GetString()
            : negotiated.RootElement.GetProperty("connectionId").GetString();

        var wsClient = _app.GetTestServer().CreateWebSocketClient();
        wsClient.ConfigureRequest = r =>
        {
            r.Headers[TestAuthHandler.RoleHeader] = AdminHost.RequiredRole;
            r.Headers["Accept-Language"] = _acceptLanguage;
        };
        _socket = await wsClient.ConnectAsync(
            new Uri($"ws://localhost{_prefix}/_blazor?id={Uri.EscapeDataString(token!)}"),
            ct
        );
        await SendRawAsync(
            Encoding.UTF8.GetBytes("{\"protocol\":\"blazorpack\",\"version\":1}\u001e"),
            WebSocketMessageType.Text,
            ct
        );
        await ReadHandshakeAsync(ct);

        var components = "[" + string.Join(',', markers) + "]";
        var id = await InvokeAsync("StartCircuit", true, ct, _baseUri, _baseUri, components, string.Empty);
        await CompleteAsync(id, ct);
    }

    /// <summary>Navigates inside the circuit the way the browser's router does after a click on a link.</summary>
    public async Task NavigateAsync(string relative, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await InvokeAsync("OnLocationChanged", false, ct, _baseUri + relative, null, false);
    }

    /// <summary>Pumps messages until the received batches contain <paramref name="text"/> or the time runs out.</summary>
    public async Task<bool> WaitForTextAsync(string text, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            while (!Batches.ToString().Contains(text, StringComparison.Ordinal))
            {
                await HandleAsync(await ReceiveMessageAsync(timeout.Token), timeout.Token);
            }

            return true;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }

    private async Task CompleteAsync(string invocationId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        while (true)
        {
            var message = await ReceiveMessageAsync(timeout.Token);
            if (message is [3L, _, string id, ..] && id == invocationId)
            {
                if (message[3] is 1L)
                {
                    throw new InvalidOperationException(message[4] as string);
                }

                return;
            }

            await HandleAsync(message, timeout.Token);
        }
    }

    private async Task HandleAsync(List<object?> message, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (message is not [1L, _, _, string target, List<object?> args, ..])
        {
            return;
        }

        switch (target)
        {
            case "JS.RenderBatch":
                _ = Batches.Append(Encoding.UTF8.GetString((byte[])args[1]!).Replace('\0', ' '));
                _ = await InvokeAsync("OnRenderCompleted", false, ct, args[0], null);
                break;
            case "JS.BeginInvokeJS":
                var handle = (long)args[0]!;
                _ = await InvokeAsync(
                    "EndInvokeJSFromDotNet",
                    false,
                    ct,
                    handle,
                    true,
                    string.Create(CultureInfo.InvariantCulture, $"[{handle},true,null]")
                );
                break;
            default:
                break;
        }
    }

    private async Task<string> InvokeAsync(
        string target,
        bool expectCompletion,
        CancellationToken ct,
        params object?[] arguments
    )
    {
        ct.ThrowIfCancellationRequested();
        var id = expectCompletion ? (++_invocation).ToString(CultureInfo.InvariantCulture) : null;
        var body = new List<byte>();
        MsgPack.Write(
            body,
            new List<object?>
            {
                1L,
                new Dictionary<string, object?>(),
                id,
                target,
                arguments.ToList(),
                new List<object?>(),
            }
        );
        var frame = new List<byte>();
        var length = body.Count;
        do
        {
            var next = (byte)(length & 0x7f);
            length >>= 7;
            frame.Add(length > 0 ? (byte)(next | 0x80) : next);
        } while (length > 0);
        frame.AddRange(body);
        await SendRawAsync([.. frame], WebSocketMessageType.Binary, ct);
        return id ?? string.Empty;
    }

    private ValueTask SendRawAsync(byte[] bytes, WebSocketMessageType type, CancellationToken ct) =>
        _socket!.SendAsync(new ReadOnlyMemory<byte>(bytes), type, true, ct);

    private async Task FillAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var buffer = new byte[16 * 1024];
        var result = await _socket!.ReceiveAsync(buffer, ct);
        if (result.MessageType == WebSocketMessageType.Close)
        {
            throw new InvalidOperationException($"The server closed the connection: {result.CloseStatus}.");
        }

        _pending.AddRange(buffer.AsSpan(0, result.Count).ToArray());
    }

    private async Task ReadHandshakeAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        while (!_pending.Contains(Separator))
        {
            await FillAsync(ct);
        }

        var response = Encoding.UTF8.GetString([.. _pending.Take(_pending.IndexOf(Separator))]);
        _pending.RemoveRange(0, _pending.IndexOf(Separator) + 1);
        if (response.Contains("error", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(response);
        }
    }

    private async Task<List<object?>> ReceiveMessageAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        while (true)
        {
            // length prefix: 7 bits per byte, least significant group first
            var length = 0;
            var shift = 0;
            var index = 0;
            var complete = false;
            while (index < _pending.Count)
            {
                var b = _pending[index++];
                length |= (b & 0x7f) << shift;
                shift += 7;
                if ((b & 0x80) == 0)
                {
                    complete = true;
                    break;
                }
            }

            if (complete && _pending.Count >= index + length)
            {
                var payload = _pending.GetRange(index, length).ToArray();
                _pending.RemoveRange(0, index + length);
                var position = 0;
                return (List<object?>)MsgPack.Read(payload, ref position)!;
            }

            await FillAsync(ct);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_socket is null)
        {
            return;
        }

        if (_socket.State == WebSocketState.Open)
        {
            await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        }

        _socket.Dispose();
    }

    /// <summary>The subset of MessagePack that BlazorPack messages use.</summary>
    private static class MsgPack
    {
        public static void Write(List<byte> o, object? value)
        {
            switch (value)
            {
                case null:
                    o.Add(0xc0);
                    break;
                case bool b:
                    o.Add(b ? (byte)0xc3 : (byte)0xc2);
                    break;
                case int i:
                    Write(o, (long)i);
                    break;
                case long l when l >= 0 && l < 128:
                    o.Add((byte)l);
                    break;
                case long l when l >= 0:
                    o.Add(0xcf);
                    var big = new byte[8];
                    BinaryPrimitives.WriteInt64BigEndian(big, l);
                    o.AddRange(big);
                    break;
                case string s:
                    var utf8 = Encoding.UTF8.GetBytes(s);
                    o.Add(0xdb);
                    var len = new byte[4];
                    BinaryPrimitives.WriteInt32BigEndian(len, utf8.Length);
                    o.AddRange(len);
                    o.AddRange(utf8);
                    break;
                case Dictionary<string, object?> map when map.Count == 0:
                    o.Add(0x80);
                    break;
                case List<object?> list:
                    o.Add(0xdd);
                    var count = new byte[4];
                    BinaryPrimitives.WriteInt32BigEndian(count, list.Count);
                    o.AddRange(count);
                    foreach (var item in list)
                    {
                        Write(o, item);
                    }

                    break;
                default:
                    throw new NotSupportedException(value.GetType().ToString());
            }
        }

        public static object? Read(byte[] d, ref int p)
        {
            var b = d[p++];
            if (b <= 0x7f)
            {
                return (long)b;
            }

            if (b >= 0xe0)
            {
                return (long)(sbyte)b;
            }

            if (b is >= 0x80 and <= 0x8f)
            {
                return Map(d, ref p, b & 0x0f);
            }

            if (b is >= 0x90 and <= 0x9f)
            {
                return Array(d, ref p, b & 0x0f);
            }

            if (b is >= 0xa0 and <= 0xbf)
            {
                return Str(d, ref p, b & 0x1f);
            }

            switch (b)
            {
                case 0xc0:
                    return null;
                case 0xc2:
                    return false;
                case 0xc3:
                    return true;
                case 0xc4:
                    return Bin(d, ref p, d[p++]);
                case 0xc5:
                    return Bin(d, ref p, U(d, ref p, 2));
                case 0xc6:
                    return Bin(d, ref p, U(d, ref p, 4));
                case 0xcc:
                    return (long)U(d, ref p, 1);
                case 0xcd:
                    return (long)U(d, ref p, 2);
                case 0xce:
                    return (long)U(d, ref p, 4);
                case 0xcf:
                    return (long)BinaryPrimitives.ReadUInt64BigEndian(Take(d, ref p, 8));
                case 0xd0:
                    return (long)(sbyte)d[p++];
                case 0xd1:
                    return (long)BinaryPrimitives.ReadInt16BigEndian(Take(d, ref p, 2));
                case 0xd2:
                    return (long)BinaryPrimitives.ReadInt32BigEndian(Take(d, ref p, 4));
                case 0xd3:
                    return BinaryPrimitives.ReadInt64BigEndian(Take(d, ref p, 8));
                case 0xd9:
                    return Str(d, ref p, d[p++]);
                case 0xda:
                    return Str(d, ref p, U(d, ref p, 2));
                case 0xdb:
                    return Str(d, ref p, U(d, ref p, 4));
                case 0xdc:
                    return Array(d, ref p, U(d, ref p, 2));
                case 0xdd:
                    return Array(d, ref p, U(d, ref p, 4));
                case 0xde:
                    return Map(d, ref p, U(d, ref p, 2));
                case 0xdf:
                    return Map(d, ref p, U(d, ref p, 4));
                default:
                    throw new NotSupportedException($"MessagePack type 0x{b:x2}");
            }
        }

        private static ReadOnlySpan<byte> Take(byte[] d, ref int p, int n)
        {
            var span = new ReadOnlySpan<byte>(d, p, n);
            p += n;
            return span;
        }

        private static int U(byte[] d, ref int p, int n) =>
            n switch
            {
                1 => d[p++],
                2 => BinaryPrimitives.ReadUInt16BigEndian(Take(d, ref p, 2)),
                _ => (int)BinaryPrimitives.ReadUInt32BigEndian(Take(d, ref p, 4)),
            };

        private static string Str(byte[] d, ref int p, int n)
        {
            var s = Encoding.UTF8.GetString(d, p, n);
            p += n;
            return s;
        }

        private static byte[] Bin(byte[] d, ref int p, int n)
        {
            var r = d.AsSpan(p, n).ToArray();
            p += n;
            return r;
        }

        private static List<object?> Array(byte[] d, ref int p, int n)
        {
            var list = new List<object?>(n);
            for (var i = 0; i < n; i++)
            {
                list.Add(Read(d, ref p));
            }

            return list;
        }

        private static Dictionary<string, object?> Map(byte[] d, ref int p, int n)
        {
            var map = new Dictionary<string, object?>();
            for (var i = 0; i < n; i++)
            {
                map[Convert.ToString(Read(d, ref p), CultureInfo.InvariantCulture)!] = Read(d, ref p);
            }

            return map;
        }
    }
}
