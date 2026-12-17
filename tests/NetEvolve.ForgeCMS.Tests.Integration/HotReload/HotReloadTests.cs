namespace NetEvolve.ForgeCMS.Tests.Integration.HotReload;

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.HotReload;
using NetEvolve.Pulse.Extensibility;

public class HotReloadTests
{
    private const string Development = "Development";
    private const string Production = "Production";
    private const string Tag = "<script src=\"/_forgecms/reload.js\" defer></script>";

    private static ContentChanged Changed() =>
        new()
        {
            ContentId = new ContentId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
            Path = new ContentPath("pages/about.md"),
            Kind = ChangeKind.Updated,
        };

    private static async Task<HttpResponseMessage> SendAsync(
        HotReloadHost host,
        HttpMethod method,
        string path,
        CancellationToken ct,
        string? origin = null
    )
    {
        ct.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (origin is not null)
        {
            _ = request.Headers.TryAddWithoutValidation("Origin", origin);
        }

        return await host.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
    }

    private static Task<HttpResponseMessage> GetAsync(HotReloadHost host, string path, CancellationToken ct) =>
        SendAsync(host, HttpMethod.Get, path, ct);

    private static Task<HttpResponseMessage> OpenAsync(
        HotReloadHost host,
        CancellationToken ct,
        string? origin = null,
        HttpMethod? method = null
    ) => SendAsync(host, method ?? HttpMethod.Get, "/_forgecms/reload", ct, origin);

    private static async Task<string> ReadEventAsync(StreamReader reader, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var block = new List<string>();
        while (await reader.ReadLineAsync(timeout.Token) is { } line)
        {
            if (line.Length == 0)
            {
                if (block.Exists(l => l.StartsWith("event:", StringComparison.Ordinal)))
                {
                    return string.Join('\n', block);
                }

                block.Clear();
            }
            else
            {
                block.Add(line);
            }
        }

        return string.Empty;
    }

    private static async Task WaitForConnectionsAsync(HotReloadHost host, int expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var hub = host.Services.GetRequiredService<HotReloadHub>();
        var until = DateTime.UtcNow.AddSeconds(10);
        while (hub.ConnectionCount != expected && DateTime.UtcNow < until)
        {
            await Task.Delay(10, ct);
        }

        _ = await Assert.That(hub.ConnectionCount).IsEqualTo(expected);
    }

    [Test]
    public async Task Development_ContentChanged_SendsOneReloadEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(Development, cancellationToken: ct);
        using var response = await OpenAsync(host, ct);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));

        await host.PublishAsync(Changed(), ct);
        var message = await ReadEventAsync(reader, ct);

        _ = await Assert.That(message).IsEqualTo("event: reload\ndata: reload");
    }

    [Test]
    public async Task Development_AssetAndConfigurationChanges_SendReload(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(Development, cancellationToken: ct);
        using var response = await OpenAsync(host, ct);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));

        await host.PublishAsync(
            new AssetChanged
            {
                AssetId = AssetId.New(),
                Path = new AssetPath("media/a.png"),
                Kind = ChangeKind.Created,
            },
            ct
        );
        var asset = await ReadEventAsync(reader, ct);
        await host.PublishAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, ct);
        var configuration = await ReadEventAsync(reader, ct);

        _ = await Assert.That(asset).IsEqualTo("event: reload\ndata: reload");
        _ = await Assert.That(configuration).IsEqualTo("event: reload\ndata: reload");
    }

    [Test]
    public async Task Development_Stream_HasEventStreamHeadersAndNoCors(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(Development, cancellationToken: ct);
        using var response = await OpenAsync(host, ct);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(response.Content.Headers.ContentType?.MediaType).IsEqualTo("text/event-stream");
        _ = await Assert.That(response.Headers.CacheControl?.NoStore).IsTrue();
        _ = await Assert
            .That(
                response
                    .Headers.Concat(response.Content.Headers)
                    .Any(h => h.Key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase))
            )
            .IsFalse();
    }

    [Test]
    public async Task Development_Stream_OnlyGetIsAllowed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(Development, cancellationToken: ct);

        foreach (
            var method in new[]
            {
                HttpMethod.Post,
                HttpMethod.Put,
                HttpMethod.Delete,
                HttpMethod.Head,
                HttpMethod.Options,
            }
        )
        {
            using var response = await OpenAsync(host, ct, method: method);
            _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.MethodNotAllowed);
            _ = await Assert.That(response.Content.Headers.Allow.Single()).IsEqualTo("GET");
        }

        _ = await Assert.That(host.Services.GetRequiredService<HotReloadHub>().ConnectionCount).IsEqualTo(0);
    }

    [Test]
    [Arguments("http://evil.test")]
    [Arguments("https://localhost")]
    [Arguments("http://localhost:81")]
    [Arguments("null")]
    public async Task Development_Stream_ForeignOrigin_IsRefused(string origin, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(Development, cancellationToken: ct);

        using var response = await OpenAsync(host, ct, origin);

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        _ = await Assert.That(host.Services.GetRequiredService<HotReloadHub>().ConnectionCount).IsEqualTo(0);
    }

    [Test]
    public async Task Development_Stream_SameOrigin_IsAccepted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(Development, cancellationToken: ct);

        using var response = await OpenAsync(host, ct, "http://localhost");

        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Development_Stream_BeyondTheLimit_AnswersServiceUnavailable(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(Development, cancellationToken: ct);
        var open = new List<HttpResponseMessage>();
        try
        {
            for (var i = 0; i < HotReloadHub.MaxConnections; i++)
            {
                var accepted = await OpenAsync(host, ct);
                open.Add(accepted);
                _ = await Assert.That(accepted.StatusCode).IsEqualTo(HttpStatusCode.OK);
            }

            using var refused = await OpenAsync(host, ct);

            _ = await Assert.That(refused.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
            _ = await Assert.That(refused.Headers.CacheControl?.NoStore).IsTrue();
        }
        finally
        {
            open.ForEach(r => r.Dispose());
        }

        await WaitForConnectionsAsync(host, 0, ct);
    }

    [Test]
    public async Task Development_ClientDisconnect_ReleasesTheConnection(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(Development, cancellationToken: ct);
        var response = await OpenAsync(host, ct);
        await WaitForConnectionsAsync(host, 1, ct);

        response.Dispose();

        await WaitForConnectionsAsync(host, 0, ct);
    }

    [Test]
    public async Task Development_HostShutdown_EndsTheStream(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(Development, cancellationToken: ct);
        using var response = await OpenAsync(host, ct);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));

        await host.StopAsync(ct);

        _ = await Assert.That(await ReadEventAsync(reader, ct)).IsEqualTo(string.Empty);
        await WaitForConnectionsAsync(host, 0, ct);
    }

    [Test]
    public async Task Development_Script_IsStaticSameOriginAndCspCompatible(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(Development, cancellationToken: ct);

        using var first = await GetAsync(host, "/_forgecms/reload.js", ct);
        var body = await first.Content.ReadAsStringAsync(ct);
        using var second = await GetAsync(host, "/_forgecms/reload.js?x=1", ct);
        using var head = await SendAsync(host, HttpMethod.Head, "/_forgecms/reload.js", ct);
        using var post = await SendAsync(host, HttpMethod.Post, "/_forgecms/reload.js", ct);

        _ = await Assert.That(first.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(first.Content.Headers.ContentType?.MediaType).IsEqualTo("text/javascript");
        _ = await Assert.That(first.Headers.CacheControl?.NoStore).IsTrue();
        _ = await Assert.That(body).Contains("new EventSource('/_forgecms/reload')");
        _ = await Assert.That(body).DoesNotContain("eval");
        _ = await Assert.That(body).DoesNotContain("Function(");
        _ = await Assert.That(body).DoesNotContain("http");
        _ = await Assert.That(await second.Content.ReadAsStringAsync(ct)).IsEqualTo(body);
        _ = await Assert.That(head.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That((await head.Content.ReadAsStringAsync(ct)).Length).IsEqualTo(0);
        _ = await Assert.That(post.StatusCode).IsEqualTo(HttpStatusCode.MethodNotAllowed);
    }

    [Test]
    [Arguments("/about")]
    [Arguments("/posts/")]
    [Arguments("/missing-page")]
    public async Task Development_Pages_EndWithTheScriptTagOnce(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(Development, cancellationToken: ct);

        using var response = await GetAsync(host, path, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        _ = await Assert.That(body.EndsWith(Tag, StringComparison.Ordinal)).IsTrue();
        _ = await Assert.That(body.Split(Tag).Length).IsEqualTo(2);
        _ = await Assert
            .That(body.IndexOf("</html>", StringComparison.OrdinalIgnoreCase))
            .IsLessThan(body.IndexOf(Tag, StringComparison.Ordinal));
    }

    [Test]
    public async Task Development_DisabledByOption_HasNeitherEndpointNorScript(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(Development, o => o.EnableHotReload = false, ct);

        using var page = await GetAsync(host, "/about", ct);
        using var script = await GetAsync(host, "/_forgecms/reload.js", ct);
        using var stream = await OpenAsync(host, ct);

        _ = await Assert.That(await page.Content.ReadAsStringAsync(ct)).DoesNotContain("reload.js");
        _ = await Assert.That(script.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        _ = await Assert.That(stream.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    [Arguments(Production, null)]
    [Arguments(Production, true)]
    [Arguments(Production, false)]
    [Arguments("Staging", true)]
    public async Task OutsideDevelopment_TheFeatureDoesNotExist(string environment, bool? enable, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(environment, o => o.EnableHotReload = enable, ct);

        using var page = await GetAsync(host, "/about", ct);
        using var script = await GetAsync(host, "/_forgecms/reload.js", ct);
        using var stream = await OpenAsync(host, ct);
        using var unknown = await GetAsync(host, "/_forgecms/unknown", ct);
        using var post = await SendAsync(host, HttpMethod.Post, "/_forgecms/reload", ct);
        using var postUnknown = await SendAsync(host, HttpMethod.Post, "/_forgecms/unknown", ct);

        _ = await Assert.That(await page.Content.ReadAsStringAsync(ct)).DoesNotContain("reload.js");
        foreach (var response in new[] { script, stream, unknown })
        {
            _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
            _ = await Assert.That(await response.Content.ReadAsStringAsync(ct)).IsEqualTo(string.Empty);
            _ = await Assert.That(response.Headers.CacheControl?.NoStore).IsTrue();
            _ = await Assert
                .That(
                    response.Headers.Concat(response.Content.Headers).Select(h => h.Key).Order(StringComparer.Ordinal)
                )
                .IsEquivalentTo(
                    unknown.Headers.Concat(unknown.Content.Headers).Select(h => h.Key).Order(StringComparer.Ordinal)
                );
        }

        _ = await Assert.That(post.StatusCode).IsEqualTo(postUnknown.StatusCode);
        _ = await Assert.That(host.Services.GetService<HotReloadHub>()).IsNull();
        _ = await Assert
            .That(host.Services.GetServices<IEventHandler<ContentChanged>>().OfType<HotReloadHandler>().Any())
            .IsFalse();
    }

    [Test]
    public async Task OutsideDevelopment_EnabledByConfiguration_IsForcedOffWithOneWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(Production, o => o.EnableHotReload = true, ct);
        using var page = await GetAsync(host, "/about", ct);

        var warnings = host.Logs.Entries.Where(e =>
            e.Level == LogLevel.Warning && e.Message.Contains("hot reload", StringComparison.OrdinalIgnoreCase)
        );

        _ = await Assert.That(warnings.Count()).IsEqualTo(1);
    }

    [Test]
    public async Task OutsideDevelopment_NotEnabled_LogsNoWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync(Production, cancellationToken: ct);

        _ = await Assert
            .That(host.Logs.Entries.Any(e => e.Message.Contains("hot reload", StringComparison.OrdinalIgnoreCase)))
            .IsFalse();
    }
}
