namespace NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

using System.Net;
using System.Net.Sockets;
using System.Text;

/// <summary>Waiting for a started site: the proxy in front of it accepts connections before the site listens.</summary>
public class ServingWaitTests
{
    [Test]
    [Timeout(30_000)] // without the answer to the second connection the server side would wait forever
    public async Task WaitUntilServingAsync_RequestRunsIntoTheClientTimeout_KeepsWaiting(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new HttpClient
        {
            BaseAddress = new Uri($"http://{listener.LocalEndpoint}/"),
            Timeout = TimeSpan.FromSeconds(1),
        };

        await Task.WhenAll(
            E2ESite.WaitUntilServingAsync(client, cancellationToken),
            AnswerTheSecondConnectionAsync(listener, cancellationToken)
        );
    }

    private static async Task AnswerTheSecondConnectionAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var silent = await listener.AcceptTcpClientAsync(cancellationToken);
        using var answered = await listener.AcceptTcpClientAsync(cancellationToken);
        var stream = answered.GetStream();
        _ = await stream.ReadAsync(new byte[1024], cancellationToken);
        var response = "HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(response), cancellationToken);
    }
}
