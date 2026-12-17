namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

public class UnreadableContentFileTests
{
    private const string Doc = "---\ntitle: Kept\n---\nx\n";

    private static async Task<IReadOnlyList<ContentItem>> ItemsAsync(FlatFileFixture fixture, CancellationToken ct) =>
        (await fixture.Store.QueryAsync(new ContentQuery("docs", 10, IncludeDrafts: true), ct)).Items;

    private static ValueTask<RouteResolution> ResolveAsync(FlatFileFixture fixture, CancellationToken ct) =>
        fixture.Services.GetRequiredService<FlatFileContentRouteIndex>().ResolveAsync("/docs/a", ct);

    private static void RebuildAll(FlatFileFixture fixture)
    {
        _ = fixture.Store.Rebuild();
        _ = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>().Rebuild();
    }

    [Test]
    public async Task UnreadableKnownFile_KeepsEntryAndRoute_WarnsOnce_AndIsUnchangedWhenReadableAgain(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", Doc);
        var before = (await ItemsAsync(fixture, ct)).Single();
        _ = await Assert.That(await ResolveAsync(fixture, ct)).IsTypeOf<PageRoute>();

        using (Permissions.Deny(Path.Combine(fixture.Root, "docs/a.md")))
        {
            RebuildAll(fixture);

            var during = (await ItemsAsync(fixture, ct)).Single();
            _ = await Assert.That(during).IsEqualTo(before);
            _ = await Assert.That(await ResolveAsync(fixture, ct)).IsTypeOf<PageRoute>();
            _ = await Assert
                .That(fixture.Warnings.Count(w => w.Contains("'docs/a.md' cannot be read", StringComparison.Ordinal)))
                .IsEqualTo(1);
        }

        RebuildAll(fixture);

        var after = (await ItemsAsync(fixture, ct)).Single();
        _ = await Assert.That(after.Version).IsEqualTo(before.Version);
    }

    [Test]
    public async Task DeletedFile_IsGone_NotKept(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", Doc);
        _ = await Assert.That(await ItemsAsync(fixture, ct)).Count().IsEqualTo(1);

        File.Delete(Path.Combine(fixture.Root, "docs/a.md"));
        RebuildAll(fixture);

        _ = await Assert.That(await ItemsAsync(fixture, ct)).IsEmpty();
        _ = await Assert.That(await ResolveAsync(fixture, ct)).IsTypeOf<RouteNotFound>();
    }

    [Test]
    public async Task UnreadableUnknownFile_IsSkippedWithWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/ok.md", Doc);
        _ = await ItemsAsync(fixture, ct);
        fixture.Write("docs/a.md", Doc);

        using (Permissions.Deny(Path.Combine(fixture.Root, "docs/a.md")))
        {
            RebuildAll(fixture);

            _ = await Assert
                .That((await ItemsAsync(fixture, ct)).Select(i => i.Path.Value))
                .IsEquivalentTo(["docs/ok.md"]);
            _ = await Assert.That(await ResolveAsync(fixture, ct)).IsTypeOf<RouteNotFound>();
            _ = await Assert
                .That(fixture.Warnings.Any(w => w.Contains("'docs/a.md' cannot be read", StringComparison.Ordinal)))
                .IsTrue();
        }
    }

    [Test]
    public async Task InvalidReadableFile_IsStillSkippedWithWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", Doc);
        _ = await ItemsAsync(fixture, ct);

        fixture.Write("docs/a.md", "---\ntitle: [unclosed\n---\nx\n");
        RebuildAll(fixture);

        _ = await Assert.That(await ItemsAsync(fixture, ct)).IsEmpty();
        _ = await Assert
            .That(fixture.Warnings.Any(w => w.Contains("InvalidFrontMatter", StringComparison.Ordinal)))
            .IsTrue();
    }

    private static (PathGuard Guard, SiteConfiguration Configuration) Setup(FlatFileFixture fixture) =>
        (new PathGuard(fixture.Root), fixture.Services.GetRequiredService<ISiteConfigurationProvider>().Current);

    [Test]
    public async Task SavedItem_MadeUnreadableBeforeAnyRescan_KeepsItsEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath("docs/a.md"),
            Title = "Saved",
        };
        var saved = await fixture.Store.SaveAsync(item, null, ct);
        _ = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>().Rebuild();

        using (Permissions.Deny(Path.Combine(fixture.Root, "docs/a.md")))
        {
            _ = fixture.Store.Rebuild();

            var during = (await ItemsAsync(fixture, ct)).Single();
            _ = await Assert.That(during.Title).IsEqualTo("Saved");
            _ = await Assert.That(during.Version).IsEqualTo(saved.Version);
            _ = await Assert.That(await ResolveAsync(fixture, ct)).IsTypeOf<PageRoute>();
        }
    }

    [Test]
    public async Task SavedItem_MadeUnreadableBeforeRouteIndexRebuild_KeepsItsRoute(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath("docs/a.md"),
            Title = "Saved",
        };
        _ = await fixture.Store.SaveAsync(item, null, ct);
        var routes = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>();

        using (Permissions.Deny(Path.Combine(fixture.Root, "docs/a.md")))
        {
            _ = routes.Rebuild();

            var route = await routes.ResolveAsync("/docs/a", ct);
            _ = await Assert.That(route).IsTypeOf<PageRoute>();
            _ = await Assert.That(((PageRoute)route).Path).IsEqualTo(item.Path);
            _ = await Assert.That((await routes.GetAddressAsync(item.Path, ct))?.Address).IsEqualTo("/docs/a");
        }
    }

    [Test]
    public async Task Build_WithoutPrevious_SkipsUnreadableFile_AndKeepsSectionBodyOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/_index.md", "---\ntitle: Section\n---\nintro\n");
        fixture.Write("docs/b.md", "---\ntitle: B\n---\nbody\n");
        fixture.Write("docs/a.md", Doc);
        var (guard, configuration) = Setup(fixture);

        using (Permissions.Deny(Path.Combine(fixture.Root, "docs/a.md")))
        {
            var index = ContentIndex.Build(guard, configuration, 1);

            _ = await Assert.That(index.Items.ContainsKey("docs/a.md")).IsFalse();
            _ = await Assert.That(index.Diagnostics.Any(d => d.Code == ContentDiagnostic.Unreadable)).IsTrue();
            _ = await Assert.That(index.Parsed["docs/_index.md"].Document.Body).IsEqualTo("intro\n");
            _ = await Assert.That(index.Parsed["docs/b.md"].Document.Body).IsEmpty();
        }
    }

    [Test]
    public async Task Build_UnreadableSectionFile_KeepsItsBodyFromThePreviousScan(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/_index.md", "---\ntitle: Section\n---\nintro\n");
        var (guard, configuration) = Setup(fixture);
        var first = ContentIndex.Build(guard, configuration, 1);

        using (Permissions.Deny(Path.Combine(fixture.Root, "docs/_index.md")))
        {
            var second = ContentIndex.Build(guard, configuration, 1, first);

            _ = await Assert.That(second.Parsed["docs/_index.md"].Document.Body).IsEqualTo("intro\n");
            _ = await Assert
                .That(second.Items["docs/_index.md"].Version)
                .IsEqualTo(first.Items["docs/_index.md"].Version);
        }
    }

    [Test]
    public async Task Read_FileThatDisappeared_IsSkippedSilently_WithAndWithoutPrevious(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", Doc);
        var (guard, configuration) = Setup(fixture);
        var known = ContentIndex.Build(guard, configuration, 1).Parsed;
        File.Delete(Path.Combine(fixture.Root, "docs/a.md"));

        foreach (var previous in new[] { null, known })
        {
            var parsed = new ConcurrentDictionary<string, (FrontMatterDocument, string)>();
            var diagnostics = new ConcurrentBag<ContentDiagnostic>();

            ContentIndex.Read(guard, "docs/a.md", parsed, diagnostics, previous);

            _ = await Assert.That(parsed).IsEmpty();
            _ = await Assert.That(diagnostics).IsEmpty();
        }
    }

    [Test]
    public async Task Read_UnreadableFile_UnknownToPrevious_IsReportedAndNotKept(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", Doc);
        var (guard, _) = Setup(fixture);

        using (Permissions.Deny(Path.Combine(fixture.Root, "docs/a.md")))
        {
            foreach (
                var previous in new IReadOnlyDictionary<string, (FrontMatterDocument Document, string Version)>?[]
                {
                    null,
                    new Dictionary<string, (FrontMatterDocument, string)>(),
                }
            )
            {
                var parsed = new ConcurrentDictionary<string, (FrontMatterDocument, string)>();
                var diagnostics = new ConcurrentBag<ContentDiagnostic>();

                ContentIndex.Read(guard, "docs/a.md", parsed, diagnostics, previous);

                _ = await Assert.That(parsed).IsEmpty();
                _ = await Assert.That(diagnostics.Single().Code).IsEqualTo(ContentDiagnostic.Unreadable);
            }
        }
    }
}
