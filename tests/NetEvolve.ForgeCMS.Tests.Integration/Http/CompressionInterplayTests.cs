namespace NetEvolve.ForgeCMS.Tests.Integration.Http;

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Preview;
using NetEvolve.ForgeCMS.Tests.Integration.Preview;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.Pulse.Extensibility;

/// <summary>Compression next to the draft preview and the hot reload stream: neither may ever be compressed.</summary>
public class CompressionInterplayTests
{
    private static readonly SeedPage Draft = new(
        "pages/draft.md",
        "Draft title",
        "Draft body " + new string('x', 2000),
        StandardSite.Meta(("draft", true))
    );

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DraftPreview_IsNeverCompressed(bool authenticated, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(
            extraPages: [Draft],
            services: s => s.AddSingleton<IPreviewAuthorizer>(new TestPreviewAuthorizer()),
            cancellationToken: ct
        );

        var response = await host.GetAsync(
            "/draft",
            headers: h =>
            {
                PreviewHost.Editor(h);
                if (authenticated)
                {
                    h["X-Test-User"] = "1";
                }
            },
            cancellationToken: ct
        );

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store, private");
        _ = await Assert.That(response.Header("Content-Encoding")).IsEmpty();
        _ = await Assert.That(response.Text()).Contains("Draft body");
    }

    [Test]
    public async Task HotReload_StreamAndScript_AreNeverCompressed_AndTheEventArrives(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(environment: "Development", cancellationToken: ct);
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, br");

        using var script = await client.GetAsync(new Uri("/_forgecms/reload.js", UriKind.Relative), ct);
        using var response = await client.GetAsync(
            new Uri("/_forgecms/reload", UriKind.Relative),
            HttpCompletionOption.ResponseHeadersRead,
            ct
        );
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        using (var scope = host.Services.CreateScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<IMediator>()
                .PublishAsync(
                    new ContentChanged
                    {
                        ContentId = new ContentId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
                        Path = new ContentPath("pages/about.md"),
                        Kind = ChangeKind.Updated,
                    },
                    ct
                );
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var lines = new List<string>();
        while (await reader.ReadLineAsync(timeout.Token) is { } line && !lines.Contains("data: reload"))
        {
            lines.Add(line);
        }

        _ = await Assert.That(script.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(script.Content.Headers.ContentEncoding).IsEmpty();
        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(response.Content.Headers.ContentEncoding).IsEmpty();
        _ = await Assert.That(response.Content.Headers.ContentType?.MediaType).IsEqualTo("text/event-stream");
        _ = await Assert.That(lines).Contains("event: reload");
    }
}
