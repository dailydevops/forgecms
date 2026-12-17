namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class FlatFileDiagnosticsTests
{
    private const string Doc = "---\ntitle: T\n---\nbody\n";

    private const string OneCollection = """
        site:
          title: T
          baseUrl: https://example.org
        collections:
          - name: docs
            folder: docs
            urlPattern: /docs/{path}
            defaultSlot: PageLayout
        """;

    // The stores scan when they are first resolved, so they are resolved before the diagnostics are read.
    private static IContentDiagnostics Diagnostics(FlatFileFixture fixture)
    {
        _ = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>();
        _ = fixture.Services.GetRequiredService<IAssetStore>();
        _ = fixture.Store;
        return fixture.Services.GetRequiredService<IContentDiagnostics>();
    }

    private static void RebuildAll(FlatFileFixture fixture)
    {
        _ = fixture.Store.Rebuild();
        _ = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>().Rebuild();
    }

    [Test]
    public async Task InvalidFrontMatter_YieldsOneEntryWithFileAndPosition_AndTheSiteStarts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/ok.md", Doc);
        fixture.Write("docs/bad.md", "---\ntitle: [unclosed\n---\nbody\n");

        var entries = Diagnostics(fixture).GetEntries("docs/bad.md");

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Code).IsEqualTo(ContentDiagnosticCodes.InvalidFrontMatter);
        _ = await Assert.That(entries[0].Severity).IsEqualTo(ContentDiagnosticSeverity.Warning);
        _ = await Assert.That(entries[0].Line).IsNotNull();
        var items = await fixture.Store.QueryAsync(new ContentQuery("docs", 10), ct);
        _ = await Assert.That(items.Items.Select(i => i.Path.Value)).IsEquivalentTo(["docs/ok.md"]);
    }

    [Test]
    public async Task InvalidFrontMatter_Fixed_DisappearsAfterRebuild()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/bad.md", "---\ntitle: [unclosed\n---\n");
        _ = await Assert.That(Diagnostics(fixture).GetEntries().Count).IsEqualTo(1);

        fixture.Write("docs/bad.md", Doc);
        RebuildAll(fixture);

        _ = await Assert.That(Diagnostics(fixture).GetEntries()).IsEmpty();
    }

    [Test]
    public async Task InvalidFile_Deleted_DisappearsAfterRebuild()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/bad.md", "---\ntitle: [unclosed\n---\n");
        _ = await Assert.That(Diagnostics(fixture).GetEntries().Count).IsEqualTo(1);

        File.Delete(Path.Combine(fixture.Root, "docs/bad.md"));
        RebuildAll(fixture);

        _ = await Assert.That(Diagnostics(fixture).GetEntries()).IsEmpty();
    }

    [Test]
    public async Task SavingAFile_ReplacesItsEntries(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/bad.md", "---\ntitle: [unclosed\n---\n");
        _ = await Assert.That(Diagnostics(fixture).GetEntries("docs/bad.md").Count).IsEqualTo(1);

        var item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath("docs/bad.md"),
            Title = "Fixed",
        };
        _ = await Assert
            .That(async () => await fixture.Store.SaveAsync(item, null, ct))
            .Throws<ContentConflictException>();
        File.Delete(Path.Combine(fixture.Root, "docs/bad.md"));
        _ = await fixture.Store.SaveAsync(item, null, ct);

        _ = await Assert.That(Diagnostics(fixture).GetEntries("docs/bad.md")).IsEmpty();
    }

    [Test]
    public async Task IgnoredFile_IsReportedWithItsPath()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/a.md", Doc);
        fixture.Write("docs/a/index.md", Doc);

        var entries = Diagnostics(fixture).GetEntries();

        _ = await Assert
            .That(
                entries.Any(e =>
                    e.Code == ContentDiagnosticCodes.IgnoredFile
                    && e.SourcePath.StartsWith("docs/a", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task RouteCollisionBetweenCollections_IsReportedForEveryFile()
    {
        using var fixture = new FlatFileFixture(
            """
            site:
              title: T
              baseUrl: https://example.org
            collections:
              - name: docs
                folder: docs
                urlPattern: /x/{slug}
                defaultSlot: PageLayout
              - name: blog
                folder: blog
                urlPattern: /x/{slug}
                defaultSlot: PostLayout
            """
        );
        fixture.Write("docs/a.md", Doc);
        fixture.Write("blog/a.md", Doc);

        var entries = Diagnostics(fixture)
            .GetEntries()
            .Where(e =>
                e.Code == ContentDiagnosticCodes.DuplicateRoute
                && e.Message.Contains("'/x/a'", StringComparison.Ordinal)
            )
            .ToList();

        _ = await Assert
            .That(entries.Select(e => e.SourcePath).Order(StringComparer.Ordinal))
            .IsEquivalentTo(["blog/a.md", "docs/a.md"]);
    }

    [Test]
    public async Task PermalinkCollision_IsReported_AndDisappearsWhenFixed()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/a.md", "---\npermalink: /same\n---\n");
        fixture.Write("docs/b.md", "---\npermalink: /same\n---\n");
        var entries = Diagnostics(fixture)
            .GetEntries()
            .Where(e => e.Code == ContentDiagnosticCodes.PermalinkCollision)
            .ToList();
        _ = await Assert.That(entries.Count).IsEqualTo(2);

        fixture.Write("docs/b.md", "---\npermalink: /other\n---\n");
        RebuildAll(fixture);

        _ = await Assert
            .That(Diagnostics(fixture).GetEntries().Any(e => e.Code == ContentDiagnosticCodes.PermalinkCollision))
            .IsFalse();
    }

    [Test]
    public async Task InvalidPermalink_IsReported()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/a.md", "---\npermalink: not-absolute\n---\n");

        _ = await Assert
            .That(
                Diagnostics(fixture).GetEntries("docs/a.md").Any(e => e.Code == ContentDiagnosticCodes.InvalidPermalink)
            )
            .IsTrue();
    }

    [Test]
    public async Task SymbolicLink_IsReported()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/a.md", Doc);
        if (
            !FlatFileFixture.TryLink(
                Path.Combine(fixture.Root, "docs/link.md"),
                Path.Combine(fixture.Root, "docs/a.md"),
                false
            )
        )
        {
            return;
        }

        _ = await Assert
            .That(
                Diagnostics(fixture).GetEntries("docs/link.md").Any(e => e.Code == ContentDiagnosticCodes.SymbolicLink)
            )
            .IsTrue();
    }

    [Test]
    public async Task TextFromFileNames_IsCleanedInEntriesAndLogs()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/evil\nname\u202e.md", "---\ntitle: [unclosed\n---\n");

        var entries = Diagnostics(fixture).GetEntries();

        _ = await Assert.That(entries.Count).IsGreaterThan(0);
        _ = await Assert
            .That(entries.All(e => !(e.SourcePath + e.Message).Any(c => char.IsControl(c) || c == '\u202e')))
            .IsTrue();
        _ = await Assert
            .That(
                fixture.Warnings.Any(w =>
                    w.Contains('\n', StringComparison.Ordinal) || w.Contains('\u202e', StringComparison.Ordinal)
                )
            )
            .IsFalse();
    }

    [Test]
    public async Task ThousandsOfBrokenFiles_KeepTheTotalCap_AndCountTheRest()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        for (var i = 0; i < 5200; i++)
        {
            fixture.Write($"docs/bad{i:D5}.md", "---\ntitle: [x\n---\n");
        }

        var diagnostics = Diagnostics(fixture);

        _ = await Assert.That(diagnostics.GetEntries().Count).IsEqualTo(5000);
        _ = await Assert.That(diagnostics.DroppedCount).IsEqualTo(200);
    }

    [Test]
    public async Task StoresWithoutASink_KeepWorkingAndKeepLogging()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/bad.md", "---\ntitle: [unclosed\n---\n");
        using var logs = new CollectingLoggerProvider();
        using var factory = new LoggerFactory([logs]);
        var guard = fixture.Services.GetRequiredService<PathGuard>();
        var configuration = fixture.Services.GetRequiredService<ISiteConfigurationProvider>();
        var options = Options.Create(new FlatFileOptions { ContentRoot = fixture.Root });

        using var store = new FlatFileContentStore(
            guard,
            configuration,
            options,
            factory.CreateLogger<FlatFileContentStore>()
        );
        var route = new FlatFileContentRouteIndex(
            guard,
            configuration,
            options,
            NullLogger<FlatFileContentRouteIndex>.Instance
        );

        _ = await Assert.That(store.Rebuild()).IsTrue();
        _ = await Assert.That(route.Rebuild()).IsTrue();
        _ = await Assert.That(logs.Entries.Any(e => e.Message.Contains("bad.md", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task ThrowingSink_NeverBreaksTheRebuild()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/bad.md", "---\ntitle: [unclosed\n---\n");
        var guard = fixture.Services.GetRequiredService<PathGuard>();
        var configuration = fixture.Services.GetRequiredService<ISiteConfigurationProvider>();
        var options = Options.Create(new FlatFileOptions { ContentRoot = fixture.Root });

        using var store = new FlatFileContentStore(
            guard,
            configuration,
            options,
            NullLogger<FlatFileContentStore>.Instance,
            new ThrowingSink()
        );

        _ = await Assert.That(store.Rebuild()).IsTrue();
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
    }
}
