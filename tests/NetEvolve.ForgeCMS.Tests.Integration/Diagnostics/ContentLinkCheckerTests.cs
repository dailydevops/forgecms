namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class ContentLinkCheckerTests
{
    private static Task<RoutingHost> StartAsync(
        IReadOnlyList<SeedPage> pages,
        Action<IServiceCollection>? services = null,
        CancellationToken ct = default
    ) => RoutingHost.StartAsync(StandardSite.Collections(), pages, services: services, cancellationToken: ct);

    private static Task<RoutingHost> StartAsync(string body, CancellationToken ct) =>
        StartAsync([new SeedPage("pages/d.md", "D", body), .. Targets], ct: ct);

    // Pages the links of the tests can point to: /about (published) and /secret (draft).
    private static readonly SeedPage[] Targets =
    [
        new("pages/about.md", "About", "about"),
        new("pages/secret.md", "Secret", "hidden", StandardSite.Meta(("draft", true))),
    ];

    private static async Task<IReadOnlyList<ContentDiagnosticEntry>> RunAsync(RoutingHost host, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await host.Services.GetRequiredService<ContentLinkChecker>().RunAsync(ct);
        return host.Services.GetRequiredService<IContentDiagnostics>().GetEntries("pages/d.md");
    }

    [Test]
    public async Task RelativeReferences_OfAFolderPage_ResolveAgainstTheFolder_AndOfAFilePageAgainstItsParent(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [
                new SeedPage("pages/docs/guide/index.md", "G", "![ok](pic.png) ![gone](gone.png) [up](../note)"),
                new SeedPage("pages/docs/guide/pic.png", "pic"),
                new SeedPage("pages/docs/note.md", "N", "[sibling](other) [folder](guide/) [gone](guide/gone)"),
                new SeedPage("pages/docs/other.md", "O", "x"),
            ],
            ct: ct
        );
        await host.Services.GetRequiredService<ContentLinkChecker>().RunAsync(ct);
        var diagnostics = host.Services.GetRequiredService<IContentDiagnostics>();

        var guide = diagnostics.GetEntries("pages/docs/guide/index.md");
        var note = diagnostics.GetEntries("pages/docs/note.md");

        _ = await Assert.That(guide.Count).IsEqualTo(1);
        _ = await Assert.That(guide[0].Code).IsEqualTo(ContentDiagnosticCodes.BrokenAssetReference);
        _ = await Assert.That(guide[0].Message).Contains("gone.png");
        _ = await Assert.That(note.Count).IsEqualTo(1);
        _ = await Assert.That(note[0].Message).Contains("guide/gone");
    }

    [Test]
    public async Task LinkToAMissingPage_YieldsOneDiagnostic(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("See [this](/nowhere) and [that](/about).", ct);

        var entries = await RunAsync(host, ct);

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Code).IsEqualTo(ContentDiagnosticCodes.BrokenInternalLink);
        _ = await Assert.That(entries[0].Message).Contains("/nowhere");
    }

    [Test]
    public async Task LinkToADraft_IsNotBroken(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("A [draft](/secret).", ct);

        _ = await Assert.That(await RunAsync(host, ct)).IsEmpty();
    }

    [Test]
    public async Task RelativeLinks_ResolveAgainstTheAddressOfThePage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("[ok](about) [also ok](./about) [bad](missing)", ct);

        var entries = await RunAsync(host, ct);

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Message).Contains("missing");
    }

    [Test]
    public async Task BrokenImage_IsAnAssetReference_AndAFoundAssetIsNot(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var assets = new InMemoryAssetStore();
        _ = await assets.SaveAsync(new AssetPath("media/logo.png"), new MemoryStream([1, 2, 3]), "image/png", null, ct);
        await using var host = await StartAsync(
            [
                new SeedPage(
                    "pages/d.md",
                    "D",
                    "![ok](/media/logo.png) ![gone](/media/gone.png) ![local](pic.png) [file](/media/doc.pdf)"
                ),
            ],
            s => s.AddSingleton<IAssetStore>(assets),
            ct
        );

        var entries = await RunAsync(host, ct);

        _ = await Assert.That(entries.Count).IsEqualTo(3);
        _ = await Assert.That(entries.All(e => e.Code == ContentDiagnosticCodes.BrokenAssetReference)).IsTrue();
    }

    [Test]
    public async Task ExternalLinks_AreClassifiedAndNeverRequested(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // Nothing listens there; a request would be refused (and the pass would report or fail).
        await using var host = await StartAsync(
            "[a](http://127.0.0.1:1/x) [b](https://example.invalid/y) [c](mailto:a@example.invalid) [d](//cdn.invalid/z) <https://example.invalid/auto>",
            ct
        );
        var watch = Stopwatch.StartNew();

        var entries = await RunAsync(host, ct);

        _ = await Assert.That(entries).IsEmpty();
        _ = await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromSeconds(5));
    }

    [Test]
    [Arguments("[x](/%2e%2e/etc/passwd)")]
    [Arguments("[x](/a/%2E%2E/b)")]
    [Arguments("[x](..%2fsecret)")]
    [Arguments("[x](/a\\b)")]
    [Arguments("[x](../../../../etc/passwd)")]
    [Arguments("[x](/ctrl%00)")]
    public async Task EncodedTraversalAndBackslash_AreReportedAndNeverFollowed(string markdown, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(markdown, ct);

        var entries = await RunAsync(host, ct);

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Code).IsEqualTo(ContentDiagnosticCodes.BrokenInternalLink);
        _ = await Assert.That(entries[0].Message).Contains("not a valid internal target");
    }

    [Test]
    public async Task FixedLink_DisappearsOnTheNextPass(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("[bad](/nowhere)", ct);
        _ = await Assert.That((await RunAsync(host, ct)).Count).IsEqualTo(1);

        _ = await host.UpdateBodyAsync("pages/d.md", "[good](/about)", ct);

        _ = await Assert.That(await RunAsync(host, ct)).IsEmpty();
    }

    [Test]
    public async Task OnePageWithThousandsOfBrokenLinks_KeepsThePerPageCap_AndCountsTheRest(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body = string.Join(' ', Enumerable.Range(0, 3000).Select(i => $"[l](/missing/{i})"));
        await using var host = await StartAsync(body, ct);

        var entries = await RunAsync(host, ct);

        _ = await Assert.That(entries.Count).IsEqualTo(200);
        _ = await Assert.That(host.Services.GetRequiredService<IContentDiagnostics>().DroppedCount).IsEqualTo(2800);
    }

    [Test]
    public async Task HugePage_IsBounded(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body = string.Concat(Enumerable.Repeat("[l](/missing) ", 400_000));
        await using var host = await StartAsync(body, ct);
        var watch = Stopwatch.StartNew();

        var entries = await RunAsync(host, ct);

        _ = await Assert.That(entries.Count).IsLessThanOrEqualTo(200);
        _ = await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromSeconds(30));
    }

    [Test]
    public async Task ThousandsOfBrokenPages_KeepTheTotalCap(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = Enumerable
            .Range(0, 5200)
            .Select(i => new SeedPage($"pages/p{i:D5}.md", $"P{i}", "[bad](/missing)"))
            .ToList();
        await using var host = await StartAsync(pages, ct: ct);
        await host.Services.GetRequiredService<ContentLinkChecker>().RunAsync(ct);

        var diagnostics = host.Services.GetRequiredService<IContentDiagnostics>();

        _ = await Assert
            .That(diagnostics.GetEntries().Count(e => e.Code == ContentDiagnosticCodes.BrokenInternalLink))
            .IsLessThanOrEqualTo(5000);
        _ = await Assert.That(diagnostics.GetEntries().Count).IsLessThanOrEqualTo(5000);
        _ = await Assert.That(diagnostics.DroppedCount).IsGreaterThanOrEqualTo(200);
    }

    [Test]
    public async Task AnIndexRebuildNotification_RunsAPass_AndCoalescesBursts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("[bad](/nowhere)", ct);
        var diagnostics = host.Services.GetRequiredService<IContentDiagnostics>();
        var sink = host.Services.GetRequiredService<IContentDiagnosticsSink>();
        _ = await Assert.That(diagnostics.GetEntries("pages/d.md")).IsEmpty();

        for (var i = 0; i < 20; i++)
        {
            sink.NotifyIndexRebuilt();
        }

        await WaitForAsync(() => diagnostics.GetEntries("pages/d.md").Count == 1, ct);

        _ = await host.UpdateBodyAsync("pages/d.md", "[good](/about)", ct);
        sink.NotifyIndexRebuilt();
        await WaitForAsync(() => diagnostics.GetEntries("pages/d.md").Count == 0, ct);
    }

    [Test]
    public async Task AFailingStore_NeverEscapes_AndTheOldDiagnosticsStay(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var failing = new FailingStore();
        var logs = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var services = new ServiceCollection();
        _ = services.AddLogging(b => b.AddProvider(new ListLogger(logs)));
        _ = services.AddForgeCms().UseTempAuditDirectory();
        _ = services.AddSingleton<IContentStore>(failing);
        _ = services.AddSingleton<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>(
            new NetEvolve.ForgeCMS.Tests.Contracts.Routing.InMemoryContentRouteIndex([], [])
        );
        _ = services.AddSingleton<ISiteConfigurationProvider>(
            new FixedConfiguration(
                new SiteConfiguration("S", new Uri("https://example.test/"), StandardSite.Collections(), null, "en")
            )
        );
        await using var provider = services.BuildServiceProvider();
        var sink = provider.GetRequiredService<IContentDiagnosticsSink>();
        sink.ReplaceAll(
            "core.links",
            [new(ContentDiagnosticSeverity.Warning, "BrokenInternalLink", "a.md", null, null, "old")]
        );
        var checker = provider.GetRequiredService<ContentLinkChecker>();

        checker.Request();
        await WaitForAsync(() => logs.Any(l => l.Contains("link check failed", StringComparison.Ordinal)), ct);

        _ = await Assert.That(provider.GetRequiredService<IContentDiagnostics>().GetEntries("a.md").Count).IsEqualTo(1);
    }

    [Test]
    public async Task AFailingPage_IsLoggedAndTheRestIsStillChecked(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new SelectiveFailingStore();
        await using var host = await StartAsync(
            [new SeedPage("pages/d.md", "D", "[bad](/nowhere)"), new SeedPage("pages/e.md", "E", "text")],
            s => s.AddSingleton<IContentStore>(store),
            ct
        );
        store.Inner = host.Parts.Store;

        await host.Services.GetRequiredService<ContentLinkChecker>().RunAsync(ct);

        _ = await Assert
            .That(host.Services.GetRequiredService<IContentDiagnostics>().GetEntries("pages/d.md").Count)
            .IsEqualTo(1);
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Any(e =>
                    e.Message.Contains("pages/e.md", StringComparison.Ordinal) && e.Level == LogLevel.Warning
                )
            )
            .IsTrue();
    }

    private static async Task WaitForAsync(Func<bool> condition, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var until = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            ct.ThrowIfCancellationRequested();
            _ = await Assert.That(DateTime.UtcNow).IsLessThan(until);
            await Task.Delay(20, ct);
        }
    }

    private sealed class FailingStore : IContentStore
    {
        public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct) =>
            throw new IOException("boom");

        public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct) =>
            throw new IOException("boom");

        public ValueTask<ContentItem> SaveAsync(
            ContentItem item,
            ContentVersion? expectedVersion,
            CancellationToken ct
        ) => throw new IOException("boom");

        public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
            throw new IOException("boom");
    }

    private sealed class SelectiveFailingStore : IContentStore
    {
        public NetEvolve.ForgeCMS.Tests.Contracts.Content.InMemoryContentStore? Inner { get; set; }

        public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct) =>
            path.Value == "pages/e.md" ? throw new IOException("boom") : Inner!.GetAsync(path, ct);

        public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct) =>
            Inner!.QueryAsync(query, ct);

        public ValueTask<ContentItem> SaveAsync(
            ContentItem item,
            ContentVersion? expectedVersion,
            CancellationToken ct
        ) => Inner!.SaveAsync(item, expectedVersion, ct);

        public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
            Inner!.DeleteAsync(path, expectedVersion, ct);
    }

    private sealed class ListLogger(System.Collections.Concurrent.ConcurrentQueue<string> logs) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new Sink(logs);

        public void Dispose() { }

        private sealed class Sink(System.Collections.Concurrent.ConcurrentQueue<string> logs) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter
            ) => logs.Enqueue(formatter(state, exception));
        }
    }
}
