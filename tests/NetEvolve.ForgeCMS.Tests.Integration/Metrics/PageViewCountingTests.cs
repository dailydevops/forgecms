namespace NetEvolve.ForgeCMS.Tests.Integration.Metrics;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Tests.Integration.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.Preview;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class PageViewCountingTests
{
    private static Dictionary<string, object?> Meta(params (string Key, object? Value)[] values) =>
        StandardSite.Meta(values);

    private static List<object?> L(params object?[] values) => [.. values];

    private static IReadOnlyList<SeedPage> Pages() =>
        [
            .. StandardSite.Pages(),
            new SeedPage("pages/tagged.md", "Tagged", "x", Meta(("tags", L("dotnet")))),
            new SeedPage("authors/jane.md", "jane", "profile", Meta(("name", "Jane Roe"))),
            new SeedPage("posts/by-jane.md", "By Jane", "x", Meta(("authors", L("jane"))), StandardSite.Day),
        ];

    private static Task<RoutingHost> StartAsync(
        Action<IServiceCollection>? services = null,
        Action<WebApplication>? endpoints = null,
        PagingStyle style = PagingStyle.Path,
        CancellationToken ct = default
    ) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(style),
            Pages(),
            services: services,
            endpoints: endpoints,
            cancellationToken: ct
        );

    private static async Task<IReadOnlyDictionary<string, long>> ViewsAsync(RoutingHost host, CancellationToken ct)
    {
        _ = await host.Services.GetRequiredService<PageViewRecorder>().FlushAsync(ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var report = await host
            .Services.GetRequiredService<IMetricsStore>()
            .ReadAsync(new MetricsQuery(today.AddDays(-1), today.AddDays(1)), ct);
        var total = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var (key, count) in report.Days.SelectMany(d => d.PageViews))
        {
            total[key] = total.GetValueOrDefault(key) + count;
        }

        return total;
    }

    [Test]
    public async Task Page_Answered200_IsCountedUnderItsAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        _ = await host.GetAsync("/about", cancellationToken: ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);
        _ = await host.GetAsync("/", cancellationToken: ct);

        var views = await ViewsAsync(host, ct);
        _ = await Assert.That(views["/about"]).IsEqualTo(2L);
        _ = await Assert.That(views["/"]).IsEqualTo(1L);
    }

    [Test]
    public async Task Page_ConditionalRequestAnswered304_IsCounted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        var first = await host.GetAsync("/about", cancellationToken: ct);
        var etag = first.Header("ETag");

        var second = await host.GetAsync("/about", headers: h => h["If-None-Match"] = etag, cancellationToken: ct);

        var views = await ViewsAsync(host, ct);
        _ = await Assert.That(second.Status).IsEqualTo(304);
        _ = await Assert.That(views["/about"]).IsEqualTo(2L);
    }

    [Test]
    public async Task QueryString_NeverEntersTheKeyOrTheStore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        _ = await host.GetAsync("/about", "token=hunter2&utm_source=mail", cancellationToken: ct);

        var views = await ViewsAsync(host, ct);
        _ = await Assert.That(views.Keys.ToArray()).IsEquivalentTo(["/about"]);
    }

    [Test]
    public async Task PagedOverview_FoldsIntoTheBaseAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        _ = await host.GetAsync("/posts/", cancellationToken: ct);
        _ = await host.GetAsync("/posts/page/2", cancellationToken: ct);

        var views = await ViewsAsync(host, ct);
        _ = await Assert.That(views.Keys.ToArray()).IsEquivalentTo(["/posts/"]);
        _ = await Assert.That(views["/posts/"]).IsEqualTo(2L);
    }

    [Test]
    [Arguments("/tags/dotnet/")]
    [Arguments("/tags/")]
    [Arguments("/authors/jane/")]
    [Arguments("/authors/")]
    public async Task TermAndAuthorPages_AreCountedUnderTheirAddress(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);

        var views = await ViewsAsync(host, ct);
        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(views.Keys.ToArray()).IsEquivalentTo([path]);
    }

    [Test]
    [Arguments("/does-not-exist")]
    [Arguments("/about/../secret")]
    [Arguments("/posts/page/99")]
    [Arguments("/secret")]
    public async Task UnconfirmedAddress_CreatesNoKey(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsNotEqualTo(200);
        _ = await Assert.That((await ViewsAsync(host, ct)).Count).IsEqualTo(0);
    }

    [Test]
    public async Task Redirect_Head_Post_AndDocuments_AreNotCounted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var moved = await host.GetAsync("/about/", cancellationToken: ct);
        var head = await host.SendAsync("HEAD", "/about", cancellationToken: ct);
        var post = await host.SendAsync("POST", "/about", cancellationToken: ct);
        var sitemap = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        var robots = await host.GetAsync("/robots.txt", cancellationToken: ct);

        _ = await Assert.That(moved.Status).IsEqualTo(301);
        _ = await Assert.That(head.Status).IsEqualTo(200);
        _ = await Assert.That(post.Status).IsEqualTo(405);
        _ = await Assert.That(sitemap.Status).IsEqualTo(200);
        _ = await Assert.That(robots.Status).IsEqualTo(200);
        _ = await Assert.That((await ViewsAsync(host, ct)).Count).IsEqualTo(0);
    }

    [Test]
    public async Task Asset_IsNotCounted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new RecordingAssetStore();
        await store.AddAsync("media/logo.png", "png-bytes", "image/png", ct);
        await using var host = await StartAsync(s => s.AddSingleton<IAssetStore>(store), ct: ct);

        var response = await host.GetAsync("/media/logo.png", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That((await ViewsAsync(host, ct)).Count).IsEqualTo(0);
    }

    [Test]
    public async Task Preview_OfADraft_IsNotCounted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;

        var preview = await host.GetAsync("/draft", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(preview.Status).IsEqualTo(200);
        _ = await Assert.That((await ViewsAsync(host, ct)).Count).IsEqualTo(0);
    }

    [Test]
    public async Task AbortedWrite_IsNotCounted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            endpoints: app =>
                app.Use(
                    (context, next) =>
                    {
                        context.Response.Body = new AbortingStream(context.Response.Body);
                        return next(context);
                    }
                ),
            ct: ct
        );

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(500);
        _ = await Assert.That((await ViewsAsync(host, ct)).Count).IsEqualTo(0);
    }

    [Test]
    public async Task AddressThatIsNoValidKey_IsCountedInTheCollectiveRow(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var longSlug = new string('a', 300);
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [new SeedPage($"pages/{longSlug}.md", "Long", "x")],
            cancellationToken: ct
        );

        var response = await host.GetAsync($"/{longSlug}", cancellationToken: ct);

        var views = await ViewsAsync(host, ct);
        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(views.Keys.ToArray()).IsEquivalentTo([MetricsLimits.CollectiveKey]);
        _ = await Assert.That(views[MetricsLimits.CollectiveKey]).IsEqualTo(1L);
    }

    private sealed class AbortingStream(Stream inner) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new IOException("The client disconnected.");

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new IOException("The client disconnected.");
    }
}
