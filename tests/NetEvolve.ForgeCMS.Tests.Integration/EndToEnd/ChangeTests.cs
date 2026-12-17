namespace NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

using System.Net;

/// <summary>Files change while the sample runs; the next request must show the new state. These tests write only into their own temporary root.</summary>
[NotInParallel("EndToEnd")] // one site start at a time: each start builds the sample and a 2-core runner is easily starved
public class ChangeTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    private static async Task<bool> BodyContainsAsync(E2ESite site, string path, string text, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var response = await site.GetAsync(path, ct);
        return response.StatusCode == HttpStatusCode.OK
            && (await response.Content.ReadAsStringAsync(ct)).Contains(text, StringComparison.Ordinal);
    }

    private static async Task<bool> StatusIsAsync(
        E2ESite site,
        string path,
        HttpStatusCode status,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var response = await site.GetAsync(path, ct);
        return response.StatusCode == status;
    }

    [Test]
    public async Task ContentFile_CreateChangeDelete_ShowsTheNewStateOnTheNextRequest(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var site = new E2ESite("Production");
        await site.StartAsync(cancellationToken);
        var file = Path.Combine(site.Root, "pages", "live.md");

        _ = await Assert.That(await StatusIsAsync(site, "/live", HttpStatusCode.NotFound, cancellationToken)).IsTrue();

        await File.WriteAllTextAsync(file, "---\ntitle: Live\n---\nFirst version marker.\n", cancellationToken);
        _ = await Assert
            .That(
                await E2ESite.EventuallyAsync(
                    () => BodyContainsAsync(site, "/live", "First version marker.", cancellationToken),
                    Wait,
                    cancellationToken
                )
            )
            .IsTrue();

        await File.WriteAllTextAsync(file, "---\ntitle: Live\n---\nSecond version marker.\n", cancellationToken);
        _ = await Assert
            .That(
                await E2ESite.EventuallyAsync(
                    () => BodyContainsAsync(site, "/live", "Second version marker.", cancellationToken),
                    Wait,
                    cancellationToken
                )
            )
            .IsTrue();

        File.Delete(file);
        _ = await Assert
            .That(
                await E2ESite.EventuallyAsync(
                    () => StatusIsAsync(site, "/live", HttpStatusCode.NotFound, cancellationToken),
                    Wait,
                    cancellationToken
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task SiteConfiguration_NewCollectionWorksWithoutRestart_InvalidChangeKeepsTheLastValidOne(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var site = new E2ESite("Production");
        await site.StartAsync(cancellationToken);
        SiteContent.Write(site.Root, "notes/n1.md", "---\ntitle: N1\n---\nNote collection marker.\n");
        _ = await Assert
            .That(await StatusIsAsync(site, "/notes/n1", HttpStatusCode.NotFound, cancellationToken))
            .IsTrue();

        SiteContent.Write(
            site.Root,
            "forgecms.yaml",
            SiteContent.Config
                + "\n  - name: notes\n    folder: notes\n    urlPattern: /notes/{slug}\n    defaultSlot: PageLayout\n"
        );
        _ = await Assert
            .That(
                await E2ESite.EventuallyAsync(
                    () => BodyContainsAsync(site, "/notes/n1", "Note collection marker.", cancellationToken),
                    Wait,
                    cancellationToken
                )
            )
            .IsTrue();

        SiteContent.Write(site.Root, "forgecms.yaml", "collections: [this is: not valid yaml\n");
        // The invalid file is picked up (a new page proves the watcher ran); the last valid configuration stays in force.
        SiteContent.Write(site.Root, "pages/after-invalid.md", "---\ntitle: After\n---\nAfter invalid marker.\n");
        _ = await Assert
            .That(
                await E2ESite.EventuallyAsync(
                    () => BodyContainsAsync(site, "/after-invalid", "After invalid marker.", cancellationToken),
                    Wait,
                    cancellationToken
                )
            )
            .IsTrue();
        using var stillServed = await site.GetAsync("/notes/n1", cancellationToken);

        _ = await Assert.That(stillServed.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(await site.WaitForLogAsync("forgecms.yaml", Wait, cancellationToken)).IsTrue();
    }

    [Test]
    public async Task HotReload_StreamExistsInDevelopmentAndEmitsOnChange_NotInProduction(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var production = new E2ESite("Production");
        await production.StartAsync(cancellationToken);
        using var absent = await production.GetAsync("/_forgecms/reload", cancellationToken);

        await using var development = new E2ESite("Development");
        await development.StartAsync(cancellationToken);
        using var stream = await development.Client.GetAsync(
            new Uri("/_forgecms/reload", UriKind.Relative),
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken
        );
        SiteContent.Write(development.Root, "pages/reloaded.md", "---\ntitle: R\n---\nReload marker.\n");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Wait);
        using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync(limit.Token));
        var sawReload = false;
        while (!sawReload && await reader.ReadLineAsync(limit.Token) is { } line)
        {
            sawReload = line.StartsWith("event: reload", StringComparison.Ordinal);
        }

        _ = await Assert.That(absent.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        _ = await Assert.That(stream.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(stream.Content.Headers.ContentType?.MediaType).IsEqualTo("text/event-stream");
        _ = await Assert.That(sawReload).IsTrue();
    }
}
