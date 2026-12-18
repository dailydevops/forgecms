namespace NetEvolve.ForgeCMS.Tests.Integration.StaticOnDemand;

using Microsoft.AspNetCore.Http;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Tests.Integration.Preview;

public class StaticOnDemandTests
{
    private static readonly string[] HeaderNames =
    [
        "Content-Type",
        "Content-Length",
        "ETag",
        "Cache-Control",
        "X-Content-Type-Options",
    ];

    private static void AssertSameHeaders(
        NetEvolve.ForgeCMS.Tests.Integration.Routing.RoutingResponse expected,
        NetEvolve.ForgeCMS.Tests.Integration.Routing.RoutingResponse actual
    )
    {
        var left = expected.Headers.OrderBy(h => h.Key, StringComparer.Ordinal).Select(h => $"{h.Key}={h.Value}");
        var right = actual.Headers.OrderBy(h => h.Key, StringComparer.Ordinal).Select(h => $"{h.Key}={h.Value}");
        if (!left.SequenceEqual(right, StringComparer.Ordinal))
        {
            throw new InvalidOperationException("The headers differ.");
        }
    }

    private static ContentChanged Changed(StaticHost host) =>
        new()
        {
            ContentId = host.Parts.Items[0].Id,
            Path = host.Parts.Items[0].Path,
            Kind = ChangeKind.Updated,
            Version = host.Parts.Items[0].Version,
        };

    [Test]
    public async Task SecondRequest_IsServedFromDisk_WithTheSameBytesAndHeaders(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);

        var first = await host.GetAsync("/about", cancellationToken: ct);
        _ = await Assert.That(host.StoredFiles).IsEquivalentTo(["c/about/index.html"]);
        await host.ForgetMemoryAsync(ct);
        var rendersBefore = host.Parts.Counter.Renders;
        var second = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(rendersBefore);
        _ = await Assert.That(second.Status).IsEqualTo(200);
        _ = await Assert.That(second.Body).IsEqualTo(first.Body);
        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(host.Store, "pages", "c", "about", "index.html"), ct))
            .IsEqualTo(first.Body);
        AssertSameHeaders(first, second);
        foreach (var name in HeaderNames)
        {
            _ = await Assert.That(second.Header(name)).IsEqualTo(first.Header(name));
        }
    }

    [Test]
    public async Task FileServed_HeadAndConditionalRequests_BehaveLikeARenderedPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);
        var first = await host.GetAsync("/about", cancellationToken: ct);
        await host.ForgetMemoryAsync(ct);
        var renders = host.Parts.Counter.Renders;

        var head = await host.SendAsync("HEAD", "/about", cancellationToken: ct);
        await host.ForgetMemoryAsync(ct);
        var conditional = await host.GetAsync("/about", h => h.IfNoneMatch = first.Header("ETag"), ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(renders);
        _ = await Assert.That(head.Status).IsEqualTo(200);
        _ = await Assert.That(head.Body).IsEqualTo(string.Empty);
        _ = await Assert.That(head.Header("ETag")).IsEqualTo(first.Header("ETag"));
        _ = await Assert.That(head.Header("Content-Length")).IsEqualTo(first.Header("Content-Length"));
        _ = await Assert.That(conditional.Status).IsEqualTo(304);
        _ = await Assert.That(conditional.Header("ETag")).IsEqualTo(first.Header("ETag"));
        _ = await Assert.That(conditional.Header("Cache-Control")).IsEqualTo(first.Header("Cache-Control"));
    }

    [Test]
    public async Task Overviews_AreStoredPerPageAndServedFromDisk(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);
        var one = await host.GetAsync("/posts/", cancellationToken: ct);
        var two = await host.GetAsync("/posts/page/2", cancellationToken: ct);
        await host.ForgetMemoryAsync(ct);
        var renders = host.Parts.Counter.Renders;

        var again = await host.GetAsync("/posts/page/2", cancellationToken: ct);
        var againOne = await host.GetAsync("/posts/", cancellationToken: ct);

        _ = await Assert
            .That(host.StoredFiles.Order())
            .IsEquivalentTo(["o/1/posts/index.html", "o/2/posts/index.html"]);
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(renders);
        _ = await Assert.That(again.Body).IsEqualTo(two.Body);
        _ = await Assert.That(againOne.Body).IsEqualTo(one.Body);
    }

    [Test]
    public async Task ContentChange_RemovesTheFilesAndTheNextRequestRendersFreshContent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);
        _ = await host.GetAsync("/posts/", cancellationToken: ct);
        _ = await Assert.That(host.StoredFiles.Length).IsEqualTo(2);

        var item = await host.Parts.Store.GetAsync(new ContentPath("pages/about.md"), ct);
        _ = await host.Parts.Store.SaveAsync(item! with { Body = "Brand new text" }, item.Version, ct);
        await host.PublishAsync(
            new ContentChanged
            {
                ContentId = item.Id,
                Path = item.Path,
                Kind = ChangeKind.Updated,
                Version = item.Version,
            },
            ct
        );

        _ = await Assert.That(host.StoredFiles.Length).IsEqualTo(0);
        var fresh = await host.GetAsync("/about", cancellationToken: ct);
        _ = await Assert.That(fresh.Body).Contains("Brand new text");
        _ = await Assert.That(host.StoredFiles).IsEquivalentTo(["c/about/index.html"]);
    }

    [Test]
    public async Task AssetAndConfigurationChanges_RemoveTheFiles(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);

        await host.PublishAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, ct);
        _ = await Assert.That(host.StoredFiles.Length).IsEqualTo(0);

        _ = await host.GetAsync("/about", cancellationToken: ct);
        _ = await Assert.That(host.StoredFiles.Length).IsEqualTo(1);
        await host.PublishAsync(
            new AssetChanged
            {
                AssetId = new Abstractions.Assets.AssetId(Guid.NewGuid()),
                Path = new Abstractions.Assets.AssetPath("media/x.png"),
                Kind = ChangeKind.Updated,
            },
            ct
        );
        _ = await Assert.That(host.StoredFiles.Length).IsEqualTo(0);
    }

    [Test]
    public async Task Drafts_PreviewsAndSignedInRequests_AreNeverWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);

        var anonymousDraft = await host.GetAsync("/secret", cancellationToken: ct);
        var preview = await host.GetAsync("/secret", h => h[TestPreviewAuthorizer.Header] = "1", ct);
        var signedIn = await host.GetAsync("/about", h => h["X-Test-User"] = "1", ct);

        _ = await Assert.That(anonymousDraft.Status).IsEqualTo(404);
        _ = await Assert.That(preview.Status).IsEqualTo(200);
        _ = await Assert.That(signedIn.Status).IsEqualTo(200);
        _ = await Assert.That(host.StoredFiles.Length).IsEqualTo(0);
    }

    [Test]
    public async Task SignedInRequest_NeverReadsTheFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);
        await host.ForgetMemoryAsync(ct);
        var renders = host.Parts.Counter.Renders;

        _ = await host.GetAsync("/about", h => h["X-Test-User"] = "1", ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(renders + 1);
    }

    [Test]
    public async Task ResponseThatSetsACookie_IsNeverWrittenAndNeverServedFromFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);

        var cookie = await host.GetAsync("/about", h => h["X-Test-Cookie"] = "1", ct);
        _ = await Assert.That(cookie.Status).IsEqualTo(200);
        _ = await Assert.That(host.StoredFiles.Length).IsEqualTo(0);

        _ = await host.GetAsync("/posts/", cancellationToken: ct);
        await host.ForgetMemoryAsync(ct);
        var renders = host.Parts.Counter.Renders;
        _ = await host.GetAsync("/posts/", h => h["X-Test-Cookie"] = "1", ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(renders + 1);
    }

    [Test]
    public async Task NotFoundRedirectsAndMethodErrors_AreNeverWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);

        var missing = await host.GetAsync("/nothing-here", cancellationToken: ct);
        var redirect = await host.GetAsync("/about/", cancellationToken: ct);
        var post = await host.SendAsync("POST", "/about", cancellationToken: ct);

        _ = await Assert.That(missing.Status).IsEqualTo(404);
        _ = await Assert.That(redirect.Status).IsEqualTo(301);
        _ = await Assert.That(post.Status).IsEqualTo(405);
        _ = await Assert.That(host.StoredFiles.Length).IsEqualTo(0);
    }

    [Test]
    [Arguments("/%2e%2e/etc/passwd")]
    [Arguments("/about/../../x")]
    [Arguments("/a%2F..%2F..%2Fx")]
    [Arguments("/about/./")]
    [Arguments("/..%5c..%5cx")]
    [Arguments("/c:/windows")]
    public async Task HostileRequestPaths_CannotWriteOrEscape(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsNotEqualTo(200);
        _ = await Assert.That(host.StoredFiles.Length).IsEqualTo(0);
        _ = await Assert.That(Directory.GetFiles(host.Work, "*", SearchOption.AllDirectories).Length).IsEqualTo(1); // the marker
    }

    [Test]
    public async Task SymbolicLinkInsideTheStore_ReceivesNoFile_AndThePageIsStillServed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var outside = Directory.CreateTempSubdirectory("forgecms-sod-out-").FullName;
        try
        {
            await using var host = await StaticHost.StartAsync(cancellationToken: ct);
            _ = Directory.CreateSymbolicLink(Path.Combine(host.Store, "pages", "c"), outside);

            var response = await host.GetAsync("/about", cancellationToken: ct);

            _ = await Assert.That(response.Status).IsEqualTo(200);
            _ = await Assert.That(Directory.EnumerateFileSystemEntries(outside).Any()).IsFalse();
            _ = await Assert.That(host.Warned("could not be stored")).IsTrue();
        }
        finally
        {
            Directory.Delete(outside, true);
        }
    }

    [Test]
    public async Task WriteError_NeverFailsTheRequest_AndLogsAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);
        // A directory where the file belongs makes the final rename fail.
        _ = Directory.CreateDirectory(Path.Combine(host.Store, "pages", "c", "about", "index.html"));

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("About us");
        _ = await Assert.That(host.Warned("could not be stored")).IsTrue();
    }

    [Test]
    public async Task ReadError_NeverFailsTheRequest_AndLogsAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);
        var first = await host.GetAsync("/about", cancellationToken: ct);
        await host.ForgetMemoryAsync(ct);
        var file = Path.Combine(host.Store, "pages", "c", "about", "index.html");

        // An exclusive lock makes the read fail.
        await using var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        var second = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(second.Status).IsEqualTo(200);
        _ = await Assert.That(second.Body).IsEqualTo(first.Body);
        _ = await Assert.That(host.Warned("could not be read")).IsTrue();
    }

    [Test]
    public async Task ConcurrentRequests_OfOnePage_LeaveOneCompleteFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);

        var answers = await Task.WhenAll(
            Enumerable.Range(0, 40).Select(_ => host.GetAsync("/about", cancellationToken: ct))
        );

        _ = await Assert.That(answers.Select(a => a.Body).Distinct().Count()).IsEqualTo(1);
        _ = await Assert.That(host.StoredFiles).IsEquivalentTo(["c/about/index.html"]);
        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(host.Store, "pages", "c", "about", "index.html"), ct))
            .IsEqualTo(answers[0].Body);
    }

    [Test]
    public async Task Bounds_BeyondTheFileLimit_ServeFromMemoryWithOneWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(o => o.StaticOnDemand.MaxFiles = 1, cancellationToken: ct);

        var a = await host.GetAsync("/about", cancellationToken: ct);
        var b = await host.GetAsync("/posts/post-1", cancellationToken: ct);
        var c = await host.GetAsync("/posts/post-2", cancellationToken: ct);

        _ = await Assert.That(a.Status).IsEqualTo(200);
        _ = await Assert.That(b.Status).IsEqualTo(200);
        _ = await Assert.That(c.Status).IsEqualTo(200);
        _ = await Assert.That(host.StoredFiles.Length).IsEqualTo(1);
        _ = await Assert
            .That(host.Parts.Logs.Entries.Count(e => e.Message.Contains("reached its bound", StringComparison.Ordinal)))
            .IsEqualTo(1);
    }

    [Test]
    public async Task Restart_DeletesTheFilesOfTheEarlierRunAndKeepsTheMarker(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var work = Path.Combine(Path.GetTempPath(), "forgecms-sod-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using (var first = await StaticHost.StartAsync(work: work, cancellationToken: ct))
            {
                _ = await first.GetAsync("/about", cancellationToken: ct);
                _ = await Assert.That(first.StoredFiles.Length).IsEqualTo(1);
            }

            var stale = Path.Combine(work, "store", "pages", "c", "about");
            _ = Directory.CreateDirectory(stale);
            await File.WriteAllTextAsync(Path.Combine(stale, "index.html"), "<p>stale</p>", ct);
            _ = Directory.CreateDirectory(Path.Combine(work, "store", "pages", "o", "1"));

            await using var second = await StaticHost.StartAsync(work: work, cancellationToken: ct);

            _ = await Assert.That(second.StoredFiles.Length).IsEqualTo(0);
            var page = await second.GetAsync("/about", cancellationToken: ct);
            _ = await Assert.That(page.Body).Contains("About us");
            _ = await Assert
                .That(await File.ReadAllTextAsync(Path.Combine(stale, "index.html"), ct))
                .Contains("About us");
        }
        finally
        {
            if (Directory.Exists(work))
            {
                Directory.Delete(work, true);
            }
        }
    }

    [Test]
    public async Task Development_SwitchesTheFeatureOff_WithAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(environment: "Development", cancellationToken: ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(host.StoredFiles.Length).IsEqualTo(0);
        _ = await Assert.That(Directory.Exists(host.Store)).IsFalse();
        _ = await Assert.That(host.Warned("Development")).IsTrue();
    }

    [Test]
    public async Task WithoutADirectory_NothingIsWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(
            o => o.StaticOnDemand.Directory = null,
            cancellationToken: ct
        );

        _ = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(Directory.Exists(host.Store)).IsFalse();
    }

    [Test]
    public async Task DisabledPageCache_DisablesTheFiles(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(
            o => o.PageCacheDuration = TimeSpan.Zero,
            cancellationToken: ct
        );

        _ = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(host.StoredFiles.Length).IsEqualTo(0);
    }
}
