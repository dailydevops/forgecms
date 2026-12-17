namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class RenderDiagnosticsTests
{
    private static Task<RoutingHost> StartAsync(
        string body,
        IReadOnlyDictionary<string, object?>? frontMatter = null,
        CancellationToken ct = default
    ) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(),
            [new SeedPage("pages/d.md", "D", body, frontMatter)],
            cancellationToken: ct
        );

    // The page cache is cleared by the change event, as it is when the watcher or the save handler publishes it.
    private static async Task ChangeBodyAsync(RoutingHost host, string body, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var item = await host.UpdateBodyAsync("pages/d.md", body, ct);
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
    }

    private static IReadOnlyList<ContentDiagnosticEntry> Entries(RoutingHost host, string code) =>
        [
            .. host
                .Services.GetRequiredService<IContentDiagnostics>()
                .GetEntries("pages/d.md")
                .Where(e => e.Code == code),
        ];

    [Test]
    public async Task UnknownDirective_IsReportedForThePage_OncePerName(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("::bogus\n\ntext\n\n::bogus\n\n::other", ct: ct);

        _ = await host.GetAsync("/d", cancellationToken: ct);

        var entries = Entries(host, ContentDiagnosticCodes.UnknownDirective);
        _ = await Assert.That(entries.Count).IsEqualTo(2);
        _ = await Assert.That(entries.Any(e => e.Message.Contains("'bogus'", StringComparison.Ordinal))).IsTrue();
        _ = await Assert.That(entries.Any(e => e.Message.Contains("'other'", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task UnknownDirective_IsReplacedOnTheNextRender(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("::bogus", ct: ct);
        _ = await host.GetAsync("/d", cancellationToken: ct);
        _ = await Assert.That(Entries(host, ContentDiagnosticCodes.UnknownDirective).Count).IsEqualTo(1);

        await ChangeBodyAsync(host, "fixed text", ct);
        _ = await host.GetAsync("/d", cancellationToken: ct);

        _ = await Assert.That(Entries(host, ContentDiagnosticCodes.UnknownDirective)).IsEmpty();
    }

    [Test]
    public async Task UnknownSlot_IsReportedWithTheFile_AndThePageStillRenders(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            "text",
            new Dictionary<string, object?> { ["slot"] = "Nope\r\nInjected" },
            ct
        );

        var response = await host.GetAsync("/d", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        var entries = Entries(host, ContentDiagnosticCodes.UnknownSlot);
        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Message.Any(char.IsControl)).IsFalse();
    }

    [Test]
    public async Task DirectiveLimit_IsReportedOncePerPage_AndGoneWhenTheBodyIsFixed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body = string.Join("\n\n", Enumerable.Range(0, 260).Select(n => $"::note{{kind=\"k{n}\"}}"));
        await using var host = await StartAsync(body, ct: ct);

        _ = await host.GetAsync("/d", cancellationToken: ct);

        _ = await Assert.That(Entries(host, ContentDiagnosticCodes.DirectiveLimit).Count).IsEqualTo(1);
        await ChangeBodyAsync(host, "short", ct);
        _ = await host.GetAsync("/d", cancellationToken: ct);
        _ = await Assert.That(Entries(host, ContentDiagnosticCodes.DirectiveLimit)).IsEmpty();
    }

    [Test]
    public async Task CleanPage_ReportsNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("::note{kind=\"info\"}\nfine\n::", ct: ct);

        _ = await host.GetAsync("/d", cancellationToken: ct);

        _ = await Assert
            .That(host.Services.GetRequiredService<IContentDiagnostics>().GetEntries("pages/d.md"))
            .IsEmpty();
    }

    [Test]
    public async Task AThrowingSink_NeverFailsThePage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [new SeedPage("pages/d.md", "D", "::bogus")],
            services: s => s.AddSingleton<IContentDiagnosticsSink>(new ThrowingSink()),
            cancellationToken: ct
        );

        var response = await host.GetAsync("/d", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
    }

    private sealed class ThrowingSink : IContentDiagnosticsSink
    {
        public void ReplaceForSource(
            string owner,
            string sourcePath,
            IReadOnlyCollection<ContentDiagnosticEntry> entries
        ) => throw new InvalidOperationException("sink failure");

        public void ReplaceAll(
            string owner,
            IReadOnlyCollection<ContentDiagnosticEntry> entries,
            int droppedByReporter = 0
        ) => throw new InvalidOperationException("sink failure");

        public void NotifyIndexRebuilt() => throw new InvalidOperationException("sink failure");
    }
}
