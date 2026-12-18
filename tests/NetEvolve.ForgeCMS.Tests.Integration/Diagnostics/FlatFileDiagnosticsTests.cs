namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Diagnostics;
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
    public async Task PermalinkBelowAHostReservedPrefix_YieldsOneWarningNamingFileAndPermalink()
    {
        using var fixture = new FlatFileFixture(OneCollection)
        {
            Reserved = new NetEvolve.ForgeCMS.Abstractions.Routing.ReservedPrefixSet(["/api"]),
        };
        fixture.Write("docs/a.md", "---\ntitle: T\npermalink: /api/landing\n---\nbody\n");

        var entries = Diagnostics(fixture).GetEntries("docs/a.md");

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Code).IsEqualTo(ContentDiagnosticCodes.InvalidPermalink);
        _ = await Assert.That(entries[0].Message).Contains("/api/landing");
        _ = await Assert.That(entries[0].SourcePath).IsEqualTo("docs/a.md");
    }

    [Test]
    public async Task InvalidOwner_YieldsOneWarningWithFile_AndIsNotRepeatedByRebuilds()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/a.md", "---\ntitle: T\nowner: a b\n---\nbody\n");

        var first = Diagnostics(fixture).GetEntries("docs/a.md");
        RebuildAll(fixture);
        RebuildAll(fixture);
        var entries = Diagnostics(fixture).GetEntries("docs/a.md");

        _ = await Assert.That(first.Count).IsEqualTo(1);
        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Code).IsEqualTo(ContentDiagnosticCodes.InvalidOwner);
        _ = await Assert.That(entries[0].Severity).IsEqualTo(ContentDiagnosticSeverity.Warning);
        _ = await Assert.That(entries[0].SourcePath).IsEqualTo("docs/a.md");
        _ = await Assert.That((await fixture.Store.GetAsync(new ContentPath("docs/a.md"), default))!.OwnerId).IsNull();

        fixture.Write("docs/a.md", "---\ntitle: T\nowner: user-1\n---\nbody\n");
        RebuildAll(fixture);
        _ = await Assert.That(Diagnostics(fixture).GetEntries("docs/a.md")).IsEmpty();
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

    [Test]
    public async Task BrokenLinkInAFile_IsReportedAfterTheRebuild_AndGoneWhenFixed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/a.md", Doc);
        fixture.Write("docs/b.md", "---\ntitle: B\n---\nSee [a](/docs/a), [gone](/docs/gone) and ![x](missing.png).\n");
        var diagnostics = Diagnostics(fixture);
        var checker = fixture.Services.GetRequiredService<ContentLinkChecker>();

        await checker.RunAsync(ct);

        var entries = diagnostics.GetEntries("docs/b.md");
        _ = await Assert.That(entries.Count).IsEqualTo(2);
        _ = await Assert
            .That(entries.Select(e => e.Code))
            .IsEquivalentTo([ContentDiagnosticCodes.BrokenInternalLink, ContentDiagnosticCodes.BrokenAssetReference]);

        fixture.Write("docs/b.md", "---\ntitle: B\n---\nSee [a](/docs/a).\n");
        RebuildAll(fixture);
        await checker.RunAsync(ct);

        _ = await Assert.That(diagnostics.GetEntries("docs/b.md")).IsEmpty();
    }

    [Test]
    public async Task PageLocalAsset_IsAFoundReference(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/guide/index.md", "---\ntitle: G\n---\n![pic](pic.png) ![nope](nope.png)\n");
        fixture.Write("docs/guide/pic.png", "x");
        var diagnostics = Diagnostics(fixture);

        await fixture.Services.GetRequiredService<ContentLinkChecker>().RunAsync(ct);

        _ = await Assert.That(diagnostics.GetEntries("docs/guide/index.md").Count).IsEqualTo(1);
        _ = await Assert.That(diagnostics.GetEntries("docs/guide/index.md")[0].Message).Contains("nope.png");
    }

    [Test]
    public async Task AnIndexRebuild_StartsTheLinkPass(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/b.md", "---\ntitle: B\n---\n[gone](/docs/gone)\n");
        var diagnostics = Diagnostics(fixture);

        RebuildAll(fixture);

        var until = DateTime.UtcNow.AddSeconds(15);
        while (diagnostics.GetEntries("docs/b.md").Count == 0 && DateTime.UtcNow < until)
        {
            await Task.Delay(20, ct);
        }

        _ = await Assert.That(diagnostics.GetEntries("docs/b.md").Count).IsEqualTo(1);
    }

    [Test]
    public async Task ThrowingSink_NeverBreaksSaveDeleteOrALazyRead(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/a.md", Doc);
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
        var item = (await store.GetAsync(new ContentPath("docs/a.md"), ct))!;

        var saved = await store.SaveAsync(item with { Title = "Changed" }, item.Version, ct);
        fixture.Write("docs/a.md", "---\ntitle: [unclosed\n---\n");
        var broken = await store.GetAsync(new ContentPath("docs/a.md"), ct);
        fixture.Write("docs/a.md", Doc);
        var current = (await store.GetAsync(new ContentPath("docs/a.md"), ct))!;
        await store.DeleteAsync(current.Path, current.Version!.Value, ct);

        _ = await Assert.That(saved.Title).IsEqualTo("Changed");
        _ = await Assert.That(broken).IsNull();
    }

    [Test]
    public async Task PageLocalFile_ThatCannotFollowItsPermalink_IsReported()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/g/index.md", "---\npermalink: /moved\n---\n");
        fixture.Write("docs/g/my pic.png", "x");

        var entries = Diagnostics(fixture).GetEntries("docs/g/my pic.png");

        _ = await Assert.That(entries.Any(e => e.Code == ContentDiagnosticCodes.AssetNotMoved)).IsTrue();
    }

    [Test]
    public async Task MovedPageLocalFile_CollidingWithAnAddress_IsReported()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/g/index.md", "---\npermalink: /moved\n---\n");
        fixture.Write("docs/g/pic.png", "x");
        fixture.Write("docs/other.md", "---\npermalink: /moved/pic.png\n---\n");

        var entries = Diagnostics(fixture)
            .GetEntries()
            .Where(e => e.Code == ContentDiagnosticCodes.PermalinkCollision)
            .ToList();

        _ = await Assert.That(entries.Count).IsGreaterThan(0);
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

    private static void RebuildAssets(FlatFileFixture fixture) =>
        (
            (NetEvolve.ForgeCMS.FlatFile.Assets.FlatFileAssetStore)fixture.Services.GetRequiredService<IAssetStore>()
        ).Rebuild();

    [Test]
    [Arguments("{not json", "InvalidCompanion", "unreadable")]
    [Arguments("{}", "InvalidCompanion", "noContentType")]
    [Arguments("""{"contentType":"text/html"}""", "DisallowedMediaType", null)]
    public async Task BrokenCompanion_YieldsOneEntryWithFileAndArguments_NotRepeatedByReadsAndRebuilds(
        string json,
        string code,
        string? kind,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/ok.md", Doc);
        fixture.Write("media/a.png", "x");
        fixture.Write("media/a.png.meta.json", json);
        var diagnostics = Diagnostics(fixture);

        for (var i = 0; i < 3; i++)
        {
            _ = await fixture.Services.GetRequiredService<IAssetStore>().GetAsync(new AssetPath("media/a.png"), ct);
            RebuildAssets(fixture);
        }

        var entries = diagnostics.GetEntries("media/a.png.meta.json");
        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Code).IsEqualTo(code);
        _ = await Assert.That(entries[0].Arguments.Values["file"]).IsEqualTo("media/a.png.meta.json");
        _ = await Assert.That(kind is null || entries[0].Arguments.Values["kind"] == kind).IsTrue();
        _ = await Assert
            .That(code != "DisallowedMediaType" || entries[0].Arguments.Values["mediaType"] == "text/html")
            .IsTrue();
        _ = await Assert.That(diagnostics.GetEntries().Count).IsEqualTo(1);
    }

    [Test]
    public async Task BrokenCompanion_FixedOrDeleted_DisappearsAfterRebuild()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/ok.md", Doc);
        fixture.Write("media/a.png", "x");
        fixture.Write("media/a.png.meta.json", "{not json");
        fixture.Write("media/b.png", "x");
        fixture.Write("media/b.png.meta.json", """{"contentType":"text/html"}""");
        var diagnostics = Diagnostics(fixture);
        _ = await Assert.That(diagnostics.GetEntries().Count).IsEqualTo(2);

        fixture.Write("media/a.png.meta.json", """{"contentType":"image/png"}""");
        File.Delete(Path.Combine(fixture.Root, "media/b.png.meta.json"));
        RebuildAssets(fixture);

        _ = await Assert.That(diagnostics.GetEntries()).IsEmpty();
    }

    [Test]
    public async Task BrokenCompanion_RemovedByTheStore_DisappearsAtOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/ok.md", Doc);
        fixture.Write("media/a.png", "x");
        fixture.Write("media/a.png.meta.json", "{not json");
        var diagnostics = Diagnostics(fixture);
        var store = fixture.Services.GetRequiredService<IAssetStore>();
        var info = (await store.GetAsync(new AssetPath("media/a.png"), ct))!.Info;
        _ = await Assert.That(diagnostics.GetEntries().Count).IsEqualTo(1);

        await store.DeleteAsync(new AssetPath("media/a.png"), info.Version, ct);

        _ = await Assert.That(diagnostics.GetEntries()).IsEmpty();
    }

    [Test]
    public async Task ManyBrokenCompanions_KeepTheTotalCap()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/ok.md", Doc);
        for (var i = 0; i < 5100; i++)
        {
            fixture.Write($"media/p{i:D5}.png", "x");
            fixture.Write($"media/p{i:D5}.png.meta.json", "{x");
        }

        var diagnostics = Diagnostics(fixture);

        _ = await Assert.That(diagnostics.GetEntries().Count).IsEqualTo(5000);
        _ = await Assert.That(diagnostics.DroppedCount).IsEqualTo(100);
    }
}
