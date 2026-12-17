namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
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
}
