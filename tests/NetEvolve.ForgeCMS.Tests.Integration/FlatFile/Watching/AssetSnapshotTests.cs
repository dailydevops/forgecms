namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Watching;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class AssetSnapshotTests
{
    private static string Full(FlatFileFixture f, string relative) => Path.Combine(f.Root, relative);

    [Test]
    public async Task Refresh_AbsorbsAStoreWrite_ButNotALaterExternalEdit(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var snapshot = new AssetSnapshot(new PathGuard(fixture.Root));
        snapshot.Baseline([]);

        fixture.Write("media/a.png", "store");
        snapshot.Refresh("media/a.png");
        var afterStore = snapshot.Scan([], []);
        fixture.Write("media/a.png", "external, longer");
        var afterExternal = snapshot.Scan([], []);

        _ = await Assert.That(afterStore.Count).IsEqualTo(0);
        _ = await Assert.That(afterExternal.Count).IsEqualTo(1);
        _ = await Assert.That(afterExternal[0].Kind).IsEqualTo(ChangeKind.Updated);
    }

    [Test]
    public async Task Refresh_OfADeletedFile_ForgetsIt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("media/a.png", "x");
        fixture.Write("media/a.png.meta.json", "{}");
        var snapshot = new AssetSnapshot(new PathGuard(fixture.Root));
        snapshot.Baseline([]);

        File.Delete(Full(fixture, "media/a.png"));
        File.Delete(Full(fixture, "media/a.png.meta.json"));
        snapshot.Refresh("media/a.png");

        _ = await Assert.That(snapshot.Scan([], []).Count).IsEqualTo(0);
    }

    [Test]
    public async Task Refresh_BeforeTheBaseline_DoesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var snapshot = new AssetSnapshot(new PathGuard(fixture.Root));
        fixture.Write("media/a.png", "x");

        snapshot.Refresh("media/a.png");

        _ = await Assert.That(snapshot.IsBaselined).IsFalse();
        _ = await Assert.That(snapshot.Scan([], []).Single().Kind).IsEqualTo(ChangeKind.Created);
    }

    [Test]
    public async Task UnreadableFile_KeepsItsOldState_AndIsReportedWhenReadable(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("media/a.png", "old");
        var snapshot = new AssetSnapshot(new PathGuard(fixture.Root));
        snapshot.Baseline([]);
        var unreadable = new List<string>();

        await using (
            var stream = new FileStream(Full(fixture, "media/a.png"), FileMode.Create, FileAccess.Write, FileShare.None)
        )
        {
            await stream.WriteAsync("new content"u8.ToArray(), ct);
            await stream.FlushAsync(ct);
            _ = await Assert.That(snapshot.Scan([], unreadable).Count).IsEqualTo(0);
        }

        var changes = snapshot.Scan([], unreadable);

        _ = await Assert.That(unreadable.Single()).IsEqualTo("media/a.png");
        _ = await Assert.That(changes.Single().Kind).IsEqualTo(ChangeKind.Updated);
    }

    [Test]
    public async Task MediaFolderThatIsALink_IsNotWatched(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        using var outside = new FlatFileFixture();
        outside.Write("a.png", "x");
        if (!FlatFileFixture.TryLink(Full(fixture, "media"), outside.Root, directory: true))
        {
            Skip.Test("The platform cannot create symbolic links.");
        }

        var snapshot = new AssetSnapshot(new PathGuard(fixture.Root));

        _ = await Assert.That(snapshot.Scan([], []).Count).IsEqualTo(0);
    }

    [Test]
    public async Task PageLocalAssets_AreTrackedLikeMedia(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/g/pic.png", "x");
        var snapshot = new AssetSnapshot(new PathGuard(fixture.Root));
        snapshot.Baseline(["docs/g/pic.png"]);

        File.Delete(Full(fixture, "docs/g/pic.png"));
        var changes = snapshot.Scan([], []);

        _ = await Assert.That(changes.Single().Kind).IsEqualTo(ChangeKind.Deleted);
        _ = await Assert.That(changes.Single().Path).IsEqualTo("docs/g/pic.png");
    }

    [Test]
    public async Task FilesInSubfolders_AreWatched(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var snapshot = new AssetSnapshot(new PathGuard(fixture.Root));
        snapshot.Baseline([]);

        fixture.Write("media/sub/deep/a.png", "x");
        var changes = snapshot.Scan([], []);

        _ = await Assert.That(changes.Single().Path).IsEqualTo("media/sub/deep/a.png");
        _ = await Assert.That(changes.Single().Kind).IsEqualTo(ChangeKind.Created);
    }

    [Test]
    public async Task DeletedCompanion_IsAnUpdateOfTheAsset(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("media/a.png", "x");
        fixture.Write("media/a.png.meta.json", "{}");
        var snapshot = new AssetSnapshot(new PathGuard(fixture.Root));
        snapshot.Baseline([]);

        File.Delete(Full(fixture, "media/a.png.meta.json"));
        var changes = snapshot.Scan([], []);

        _ = await Assert.That(changes.Single().Path).IsEqualTo("media/a.png");
        _ = await Assert.That(changes.Single().Kind).IsEqualTo(ChangeKind.Updated);
    }

    [Test]
    public async Task PageAssetOutsideTheContentRoot_IsIgnored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var snapshot = new AssetSnapshot(new PathGuard(fixture.Root));
        var unreadable = new List<string>();

        var changes = snapshot.Scan(["../outside.png"], unreadable);

        _ = await Assert.That(changes.Count).IsEqualTo(0);
        _ = await Assert.That(unreadable.Count).IsEqualTo(0);
    }

    [Test]
    public async Task MediaFolderThatCannotBeListed_ReportsNothing_AndStillNothingWhenReadableAgain(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("media/a.png", "x");
        fixture.Write("media/sub/b.png", "y");
        var snapshot = new AssetSnapshot(new PathGuard(fixture.Root));
        snapshot.Baseline([]);
        var unreadable = new List<string>();

        using (Permissions.Deny(Full(fixture, "media")))
        {
            _ = await Assert.That(snapshot.Scan([], unreadable).Count).IsEqualTo(0);
        }

        _ = await Assert.That(unreadable).IsEquivalentTo(["media"]);
        _ = await Assert.That(snapshot.Scan([], []).Count).IsEqualTo(0);
    }

    [Test]
    public async Task UnreadableSubfolder_KeepsItsFiles_WhileARealChangeNextToItIsReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("media/locked/x.png", "x");
        fixture.Write("media/open/y.png", "y");
        var snapshot = new AssetSnapshot(new PathGuard(fixture.Root));
        snapshot.Baseline([]);
        var unreadable = new List<string>();

        IReadOnlyList<AssetChange> changes;
        using (Permissions.Deny(Full(fixture, "media/locked")))
        {
            fixture.Write("media/open/y.png", "changed");
            changes = snapshot.Scan([], unreadable);
        }

        _ = await Assert.That(changes.Single().Path).IsEqualTo("media/open/y.png");
        _ = await Assert.That(changes.Single().Kind).IsEqualTo(ChangeKind.Updated);
        _ = await Assert.That(unreadable).IsEquivalentTo(["media/locked"]);
        _ = await Assert.That(snapshot.Scan([], []).Count).IsEqualTo(0);
    }

    [Test]
    public async Task FolderThatIsReallyGone_ReportsItsFilesAsDeleted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("media/gone/x.png", "x");
        fixture.Write("media/gone/deep/y.png", "y");
        var snapshot = new AssetSnapshot(new PathGuard(fixture.Root));
        snapshot.Baseline([]);
        var unreadable = new List<string>();

        Directory.Delete(Full(fixture, "media/gone"), recursive: true);
        var changes = snapshot.Scan([], unreadable);

        _ = await Assert
            .That(changes.Select(c => c.Path))
            .IsEquivalentTo(["media/gone/deep/y.png", "media/gone/x.png"]);
        _ = await Assert.That(changes.All(c => c.Kind == ChangeKind.Deleted)).IsTrue();
        _ = await Assert.That(unreadable.Count).IsEqualTo(0);
    }
}
