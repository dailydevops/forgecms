namespace NetEvolve.ForgeCMS.Tests.Integration.Assets;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class AssetDeliveryTests
{
    private const string Text = "0123456789abcdefghij";

    private static async Task<(RoutingHost Host, RecordingAssetStore Store)> StartAsync(
        CancellationToken ct,
        Action<ForgeCmsOptions>? options = null,
        IReadOnlyList<SeedPage>? extraPages = null
    )
    {
        ct.ThrowIfCancellationRequested();
        var store = new RecordingAssetStore();
        await store.AddAsync("media/doc.txt", Text, "text/plain", ct);
        await store.AddAsync("media/logo.png", "png-bytes", "image/png", ct);
        var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [.. StandardSite.Pages(), .. extraPages ?? []],
            options,
            services: s => s.AddSingleton<IAssetStore>(store),
            cancellationToken: ct
        );
        return (host, store);
    }

    private static Dictionary<string, object?> Draft() => StandardSite.Meta(("draft", true));

    [Test]
    public async Task Media_Get_Answers200WithTypeEtagNosniffAndCacheControl(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, store) = await StartAsync(ct);
        await using var scope = host;

        var response = await host.GetAsync("/media/logo.png", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).IsEqualTo("png-bytes");
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo("image/png");
        _ = await Assert.That(response.Header("ETag")).StartsWith("\"").And.EndsWith("\"");
        _ = await Assert.That(response.Header("X-Content-Type-Options")).IsEqualTo("nosniff");
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("public, max-age=0, must-revalidate");
        _ = await Assert.That(response.Header("Content-Disposition")).IsEmpty();
        _ = await Assert.That(store.Opened.All(s => s.IsDisposed)).IsTrue();
        _ = await Assert.That(host.Parts.CountingIndex.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task Media_Head_AnswersTheHeadersOfGetWithoutBody(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _) = await StartAsync(ct);
        await using var scope = host;

        var get = await host.GetAsync("/media/logo.png", cancellationToken: ct);
        var head = await host.SendAsync("HEAD", "/media/logo.png", cancellationToken: ct);

        _ = await Assert.That(head.Status).IsEqualTo(200);
        _ = await Assert.That(head.Body).IsEmpty();
        _ = await Assert.That(head.Header("ETag")).IsEqualTo(get.Header("ETag"));
        _ = await Assert.That(head.Header("Content-Length")).IsEqualTo(get.Header("Content-Length"));
        _ = await Assert.That(head.Header("X-Content-Type-Options")).IsEqualTo("nosniff");
    }

    [Test]
    [Arguments("POST")]
    [Arguments("PUT")]
    [Arguments("DELETE")]
    public async Task Media_MethodNotGetOrHead_Answers405WithoutStoreAccess(string method, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(method);
        var (host, store) = await StartAsync(ct);
        await using var scope = host;

        var response = await host.SendAsync(method, "/media/logo.png", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(405);
        _ = await Assert.That(response.Header("Allow")).IsEqualTo("GET, HEAD");
        _ = await Assert.That(store.Gets).IsEqualTo(0);
    }

    [Test]
    public async Task Etag_ChangesWithTheVersionAndIsStableOtherwise(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, store) = await StartAsync(ct);
        await using var scope = host;
        var first = await host.GetAsync("/media/logo.png", cancellationToken: ct);
        var again = await host.GetAsync("/media/logo.png", cancellationToken: ct);
        var info = (await store.GetAsync(new AssetPath("media/logo.png"), ct))!.Info;
        using var content = new MemoryStream("other"u8.ToArray());
        _ = await store.SaveAsync(info.Path, content, "image/png", info.Version, ct);

        var changed = await host.GetAsync("/media/logo.png", cancellationToken: ct);

        _ = await Assert.That(again.Header("ETag")).IsEqualTo(first.Header("ETag"));
        _ = await Assert.That(changed.Header("ETag")).IsNotEqualTo(first.Header("ETag"));
    }

    [Test]
    public async Task Conditional_IfNoneMatch_Answers304WithoutBodyAndKeepsValidators(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _) = await StartAsync(ct);
        await using var scope = host;
        var etag = (await host.GetAsync("/media/logo.png", cancellationToken: ct)).Header("ETag");

        var exact = await host.GetAsync("/media/logo.png", headers: h => h.IfNoneMatch = etag, cancellationToken: ct);
        var any = await host.GetAsync("/media/logo.png", headers: h => h.IfNoneMatch = "*", cancellationToken: ct);
        var other = await host.GetAsync(
            "/media/logo.png",
            headers: h => h.IfNoneMatch = "\"nope\"",
            cancellationToken: ct
        );

        _ = await Assert.That(exact.Status).IsEqualTo(304);
        _ = await Assert.That(exact.Body).IsEmpty();
        _ = await Assert.That(exact.Header("ETag")).IsEqualTo(etag);
        _ = await Assert.That(exact.Header("Cache-Control")).Contains("max-age");
        _ = await Assert.That(any.Status).IsEqualTo(304);
        _ = await Assert.That(other.Status).IsEqualTo(200);
    }

    [Test]
    public async Task Range_SingleRange_Answers206WithContentRange(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _) = await StartAsync(ct);
        await using var scope = host;

        var response = await host.GetAsync(
            "/media/doc.txt",
            headers: h => h.Range = "bytes=2-5",
            cancellationToken: ct
        );
        var suffix = await host.GetAsync("/media/doc.txt", headers: h => h.Range = "bytes=-3", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(206);
        _ = await Assert.That(response.Body).IsEqualTo("2345");
        _ = await Assert.That(response.Header("Content-Range")).IsEqualTo("bytes 2-5/20");
        _ = await Assert.That(response.Header("Accept-Ranges")).IsEqualTo("bytes");
        _ = await Assert.That(response.Header("X-Content-Type-Options")).IsEqualTo("nosniff");
        _ = await Assert.That(suffix.Body).IsEqualTo("hij");
    }

    [Test]
    public async Task Range_Unsatisfiable_Answers416(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _) = await StartAsync(ct);
        await using var scope = host;

        var response = await host.GetAsync(
            "/media/doc.txt",
            headers: h => h.Range = "bytes=100-200",
            cancellationToken: ct
        );

        _ = await Assert.That(response.Status).IsEqualTo(416);
        _ = await Assert.That(response.Header("Content-Range")).IsEqualTo("bytes */20");
    }

    [Test]
    [Arguments("bytes=0-1,2-3")]
    [Arguments("bytes=0-0,0-0,0-0,0-0,0-0,0-0,0-0,0-0,0-0,0-0")]
    [Arguments("items=0-3")]
    [Arguments("bytes=abc")]
    public async Task Range_MultipleOrMalformed_IsNeverAmplified(string range, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(range);
        var (host, _) = await StartAsync(ct);
        await using var scope = host;

        var response = await host.GetAsync("/media/doc.txt", headers: h => h.Range = range, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).IsEqualTo(Text);
        _ = await Assert.That(response.Header("Content-Range")).IsEmpty();
    }

    [Test]
    public async Task Range_IfRangeWithStaleValidator_AnswersTheWholeFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _) = await StartAsync(ct);
        await using var scope = host;
        var etag = (await host.GetAsync("/media/doc.txt", cancellationToken: ct)).Header("ETag");

        var fresh = await host.GetAsync(
            "/media/doc.txt",
            headers: h =>
            {
                h.Range = "bytes=0-1";
                h.IfRange = etag;
            },
            cancellationToken: ct
        );
        var stale = await host.GetAsync(
            "/media/doc.txt",
            headers: h =>
            {
                h.Range = "bytes=0-1";
                h.IfRange = "\"stale\"";
            },
            cancellationToken: ct
        );

        _ = await Assert.That(fresh.Status).IsEqualTo(206);
        _ = await Assert.That(stale.Status).IsEqualTo(200);
        _ = await Assert.That(stale.Body).IsEqualTo(Text);
    }

    [Test]
    public async Task LargeFile_IsStreamedIntactAndTheStreamIsDisposed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, store) = await StartAsync(ct);
        await using var scope = host;
        var big = new string('x', 3 * 1024 * 1024);
        await store.AddAsync("media/big.txt", big, "text/plain", ct);

        var response = await host.GetAsync("/media/big.txt", cancellationToken: ct);

        _ = await Assert.That(response.Body.Length).IsEqualTo(big.Length);
        _ = await Assert.That(store.Opened.All(s => s.IsDisposed)).IsTrue();
    }

    [Test]
    [Arguments("application/x-unknown")]
    [Arguments("text/html")]
    [Arguments("text/html; charset=utf-8")]
    [Arguments("application/xhtml+xml")]
    [Arguments("image/svg+xml")]
    [Arguments("text/javascript")]
    [Arguments("application/javascript")]
    [Arguments("text/css")]
    [Arguments("application/xml")]
    [Arguments("text/xml")]
    [Arguments("*/*")]
    [Arguments("image/*")]
    [Arguments("not a media type")]
    [Arguments("text/plain\r\nSet-Cookie: x=1")]
    public async Task ContentType_NotInlineSafe_IsServedAsDownloadAndWarns(string stored, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(stored);
        var (host, store) = await StartAsync(ct);
        await using var scope = host;
        await store.AddAsync("media/file.bin", "<script>alert(1)</script>", stored, ct);

        var response = await host.GetAsync("/media/file.bin", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo("application/octet-stream");
        _ = await Assert.That(response.Header("Content-Disposition")).StartsWith("attachment");
        _ = await Assert.That(response.Header("Content-Disposition")).Contains("file.bin");
        _ = await Assert.That(response.Header("X-Content-Type-Options")).IsEqualTo("nosniff");
        _ = await Assert.That(response.Headers.ContainsKey("Set-Cookie")).IsFalse();
        var warnings = host.Parts.Logs.Entries.Where(e => e.Level == LogLevel.Warning).ToList();
        _ = await Assert.That(warnings.Count).IsEqualTo(1);
        _ = await Assert.That(warnings[0].Message.Any(char.IsControl)).IsFalse();
    }

    [Test]
    [Arguments("application/pdf", "application/pdf")]
    [Arguments("image/png", "image/png")]
    [Arguments("image/webp", "image/webp")]
    [Arguments("audio/mpeg", "audio/mpeg")]
    [Arguments("video/mp4", "video/mp4")]
    [Arguments("font/woff2", "font/woff2")]
    [Arguments("text/csv", "text/csv")]
    [Arguments("application/json", "application/json")]
    [Arguments("application/zip", "application/zip")]
    [Arguments("TEXT/PLAIN; charset=evil", "TEXT/PLAIN")]
    public async Task ContentType_OnTheAllowList_IsServedInlineWithoutParameters(
        string stored,
        string expected,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(stored);
        var (host, store) = await StartAsync(ct);
        await using var scope = host;
        await store.AddAsync("media/file.dat", "data", stored, ct);

        var response = await host.GetAsync("/media/file.dat", cancellationToken: ct);

        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo(expected);
        _ = await Assert.That(response.Header("Content-Disposition")).IsEmpty();
        _ = await Assert.That(response.Header("X-Content-Type-Options")).IsEqualTo("nosniff");
    }

    [Test]
    public async Task FileName_InDisposition_IsEncodedAndCannotInjectHeaders(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, store) = await StartAsync(ct);
        await using var scope = host;
        var evil = "pages/docs/a\"\r\nSet-Cookie: x=1; \u00fc.bin";
        await store.AddAsync(evil, "x", "application/x-unknown", ct);
        host.Parts.CountingIndex.Override("/docs/evil", new PageAssetRoute(new AssetPath(evil), false));

        var response = await host.GetAsync("/docs/evil", cancellationToken: ct);

        var disposition = response.Header("Content-Disposition");
        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(disposition).StartsWith("attachment");
        _ = await Assert.That(disposition.Any(char.IsControl)).IsFalse();
        _ = await Assert.That(response.Headers.ContainsKey("Set-Cookie")).IsFalse();
        _ = await Assert.That(disposition).DoesNotContain("a\"");
    }

    [Test]
    [Arguments("/media/../doc.txt")]
    [Arguments("/media/a/../doc.txt")]
    [Arguments("/media/./doc.txt")]
    [Arguments("/media/a//doc.txt")]
    [Arguments("/media//doc.txt")]
    [Arguments("/media/a\\doc.txt")]
    [Arguments("/media\\doc.txt")]
    [Arguments("/media/%2e%2e/doc.txt")]
    [Arguments("/media/%2E%2E/doc.txt")]
    [Arguments("/media/..%2fdoc.txt")]
    [Arguments("/media/a%2Fdoc.txt")]
    [Arguments("/media/a%5cdoc.txt")]
    [Arguments("/media/a\u0001doc.txt")]
    [Arguments("/media/a\ndoc.txt")]
    [Arguments("/media/a\0doc.txt")]
    [Arguments("/media/")]
    [Arguments("/media")]
    [Arguments("/media/doc.txt/")]
    [Arguments("/Media/doc.txt")]
    [Arguments("/MEDIA/doc.txt")]
    public async Task Media_TraversalOrMalformedPath_Answers404BeforeAnyStoreAccess(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);
        var (host, store) = await StartAsync(ct);
        await using var scope = host;

        var response = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Body).IsEmpty();
        _ = await Assert.That(response.Headers.ContainsKey("ETag")).IsFalse();
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store");
        _ = await Assert.That(store.Gets).IsEqualTo(0);
        _ = await Assert.That(host.Parts.CountingIndex.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task Media_TooLongPath_Answers404BeforeAnyStoreAccess(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, store) = await StartAsync(ct);
        await using var scope = host;

        var response = await host.GetAsync("/media/" + new string('a', 2100), cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(store.Gets).IsEqualTo(0);
    }

    [Test]
    public async Task Media_Unknown_Answers404WithoutCachingOrValidators(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _) = await StartAsync(ct);
        await using var scope = host;

        var response = await host.GetAsync("/media/missing.png", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store");
        _ = await Assert.That(response.Headers.ContainsKey("ETag")).IsFalse();
    }

    [Test]
    public async Task Media_StoreRejectsThePath_Answers404AndWarnsWithoutControlCharacters(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, store) = await StartAsync(ct);
        await using var scope = host;
        store.Fault = new InvalidAssetPathException("media/x");

        var response = await host.GetAsync("/media/x\u0085y", cancellationToken: ct);
        var clean = await host.GetAsync("/media/x", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(clean.Status).IsEqualTo(404);
        var warnings = host.Parts.Logs.Entries.Where(e => e.Level == LogLevel.Warning).ToList();
        _ = await Assert.That(warnings.Count).IsEqualTo(1);
        _ = await Assert.That(warnings[0].Message).Contains("media/x");
    }

    [Test]
    public async Task Media_StoreFails_Answers500WithoutDetailsAndNoStore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, store) = await StartAsync(ct);
        await using var scope = host;
        store.Fault = new IOException("secret disk detail");

        var response = await host.GetAsync("/media/logo.png", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(500);
        _ = await Assert.That(response.Body).IsEmpty();
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store");
    }

    [Test]
    public async Task PageLocalFile_Published_IsServedAtTheAddressOfTheIndex(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, store) = await StartAsync(
            ct,
            extraPages:
            [
                new SeedPage("pages/docs/index.md", "Docs", "Body"),
                new SeedPage("pages/docs/diagram.png", "diagram"),
            ]
        );
        await using var scope = host;
        await store.AddAsync("pages/docs/diagram.png", "diagram-bytes", "image/png", ct);

        var response = await host.GetAsync("/docs/diagram.png", cancellationToken: ct);
        var slash = await host.GetAsync("/docs/diagram.png/", cancellationToken: ct);
        var head = await host.SendAsync("HEAD", "/docs/diagram.png", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).IsEqualTo("diagram-bytes");
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo("image/png");
        _ = await Assert.That(response.Header("X-Content-Type-Options")).IsEqualTo("nosniff");
        _ = await Assert.That(response.Header("ETag")).IsNotEmpty();
        _ = await Assert.That(slash.Status).IsEqualTo(404);
        _ = await Assert.That(head.Body).IsEmpty();
    }

    [Test]
    public async Task PageLocalFile_FileOfThePageButMissingInTheStore_Answers404Page(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _) = await StartAsync(
            ct,
            extraPages: [new SeedPage("pages/docs/index.md", "Docs"), new SeedPage("pages/docs/gone.png", "gone")]
        );
        await using var scope = host;

        var response = await host.GetAsync("/docs/gone.png", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Body).Contains("<h1>Not found</h1>");
    }

    [Test]
    public async Task PageLocalFile_OfADraft_AnswersTheSame404AsAnUnknownAddressWithoutStoreAccess(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, store) = await StartAsync(
            ct,
            extraPages:
            [
                new SeedPage("pages/hidden/index.md", "Hidden", "x", Draft()),
                new SeedPage("pages/hidden/file.png", "file"),
            ]
        );
        await using var scope = host;
        await store.AddAsync("pages/hidden/file.png", "secret-bytes", "image/png", ct);
        var unknown = await host.GetAsync("/zzzzzzzzzz1/file.png", cancellationToken: ct);
        var before = store.Gets;

        var draft = await host.GetAsync("/hidden/file.png", cancellationToken: ct);
        var draftHead = await host.SendAsync("HEAD", "/hidden/file.png", cancellationToken: ct);

        _ = await Assert.That(draft.Status).IsEqualTo(404);
        _ = await Assert.That(draftHead.Status).IsEqualTo(404);
        _ = await Assert.That(Join(draft)).IsEqualTo(Join(unknown));
        _ = await Assert
            .That(draft.Body.Replace("/hidden/file.png", "{p}", StringComparison.Ordinal))
            .IsEqualTo(unknown.Body.Replace("/zzzzzzzzzz1/file.png", "{p}", StringComparison.Ordinal));
        _ = await Assert.That(store.Gets).IsEqualTo(before);
        _ = await Assert.That(draft.Body).DoesNotContain("secret-bytes");
    }

    private static string Join(RoutingResponse response) =>
        string.Join(
            '|',
            response
                .Headers.Where(h => h.Key != "Content-Length")
                .OrderBy(h => h.Key, StringComparer.Ordinal)
                .Select(h => $"{h.Key}={h.Value}")
        );

    [Test]
    [Arguments(3600, "public, max-age=3600, must-revalidate")]
    [Arguments(0, "public, max-age=0, must-revalidate")]
    [Arguments(-5, "public, max-age=0, must-revalidate")]
    public async Task CacheControl_FollowsAssetCacheMaxAge(int seconds, string expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(expected);
        var (host, _) = await StartAsync(ct, o => o.AssetCacheMaxAge = TimeSpan.FromSeconds(seconds));
        await using var scope = host;

        var response = await host.GetAsync("/media/logo.png", cancellationToken: ct);

        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo(expected);
    }

    [Test]
    public async Task Fallback_HostEndpointBelowMedia_WinsOverTheAssetDelivery(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new RecordingAssetStore();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            StandardSite.Pages(),
            services: s => s.AddSingleton<IAssetStore>(store),
            endpoints: app => _ = app.MapGet("/media/custom", () => "host"),
            cancellationToken: ct
        );

        var response = await host.GetAsync("/media/custom", cancellationToken: ct);

        _ = await Assert.That(response.Body).IsEqualTo("host");
        _ = await Assert.That(store.Gets).IsEqualTo(0);
    }
}
