namespace NetEvolve.ForgeCMS.Tests.Unit.StaticOnDemand;

using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.StaticOnDemand;

public class StaticPageStoreTests
{
    private static readonly byte[] Html = Encoding.UTF8.GetBytes("<p>synthetic</p>");

    private static string NewDir() => Directory.CreateTempSubdirectory("forgecms-sod-").FullName;

    private static StaticPageStore NewStore(Action<ForgeCmsOptions>? configure = null)
    {
        var options = new ForgeCmsOptions();
        configure?.Invoke(options);
        return new StaticPageStore(Options.Create(options), NullLogger<StaticPageStore>.Instance);
    }

    private static string[] Files(string directory) =>
        [.. Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)];

    [Test]
    public async Task Initialize_EmptyOrMissingDirectory_CreatesMarkerAndPages(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var parent = NewDir();
        try
        {
            var target = Path.Combine(parent, "store");
            NewStore().Initialize(target);

            _ = await Assert
                .That(await File.ReadAllTextAsync(Path.Combine(target, StaticPageStore.MarkerName), ct))
                .IsEqualTo(StaticPageStore.MarkerText);
            _ = await Assert.That(Directory.Exists(Path.Combine(target, "pages"))).IsTrue();
        }
        finally
        {
            Directory.Delete(parent, true);
        }
    }

    [Test]
    public async Task Initialize_NonEmptyWithoutMarker_FailsAndDeletesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        try
        {
            var foreign = Path.Combine(dir, "notes.txt");
            await File.WriteAllTextAsync(foreign, "keep", ct);

            _ = await Assert.That(() => NewStore().Initialize(dir)).Throws<InvalidOperationException>();

            _ = await Assert.That(File.Exists(foreign)).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public async Task Initialize_MarkerWithOtherContent_Fails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(dir, StaticPageStore.MarkerName), "someone else", ct);

            _ = await Assert.That(() => NewStore().Initialize(dir)).Throws<InvalidOperationException>();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public async Task Initialize_ForeignEntryBesideTheMarker_FailsAndDeletesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        try
        {
            NewStore().Initialize(dir);
            var page = Path.Combine(dir, "pages", "c", "about");
            _ = Directory.CreateDirectory(page);
            await File.WriteAllBytesAsync(Path.Combine(page, "index.html"), Html, ct);
            var foreign = Path.Combine(dir, "other.txt");
            await File.WriteAllTextAsync(foreign, "keep", ct);

            _ = await Assert.That(() => NewStore().Initialize(dir)).Throws<InvalidOperationException>();

            _ = await Assert.That(File.Exists(foreign)).IsTrue();
            _ = await Assert.That(File.Exists(Path.Combine(page, "index.html"))).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public async Task Initialize_ForeignFileBelowPages_FailsAndDeletesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        try
        {
            NewStore().Initialize(dir);
            var sub = Path.Combine(dir, "pages", "c");
            _ = Directory.CreateDirectory(sub);
            var mine = Path.Combine(sub, "index.html");
            var foreign = Path.Combine(sub, "secret.docx");
            await File.WriteAllBytesAsync(mine, Html, ct);
            await File.WriteAllTextAsync(foreign, "keep", ct);

            _ = await Assert.That(() => NewStore().Initialize(dir)).Throws<InvalidOperationException>();

            _ = await Assert.That(File.Exists(foreign)).IsTrue();
            _ = await Assert.That(File.Exists(mine)).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public async Task Initialize_SymbolicLinkBelowPages_FailsAndNeverTouchesTheTarget(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        var outside = NewDir();
        try
        {
            NewStore().Initialize(dir);
            var victim = Path.Combine(outside, "victim.txt");
            await File.WriteAllTextAsync(victim, "keep", ct);
            _ = Directory.CreateSymbolicLink(Path.Combine(dir, "pages", "c"), outside);

            _ = await Assert.That(() => NewStore().Initialize(dir)).Throws<InvalidOperationException>();

            _ = await Assert.That(File.Exists(victim)).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, true);
            Directory.Delete(outside, true);
        }
    }

    [Test]
    public async Task Initialize_PagesIsASymbolicLink_FailsAndNeverTouchesTheTarget(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        var outside = NewDir();
        try
        {
            NewStore().Initialize(dir);
            Directory.Delete(Path.Combine(dir, "pages"));
            var victim = Path.Combine(outside, "index.html");
            await File.WriteAllTextAsync(victim, "keep", ct);
            _ = Directory.CreateSymbolicLink(Path.Combine(dir, "pages"), outside);

            _ = await Assert.That(() => NewStore().Initialize(dir)).Throws<InvalidOperationException>();

            _ = await Assert.That(File.Exists(victim)).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, true);
            Directory.Delete(outside, true);
        }
    }

    [Test]
    public async Task Initialize_DeletesOnlyWhatAnEarlierRunWrote(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        try
        {
            var first = NewStore();
            first.Initialize(dir);
            await first.TryWriteAsync("c", "/about", Html, first.Generation, ct);
            await first.TryWriteAsync(Path.Combine("o", "1"), "/posts/", Html, first.Generation, ct);
            _ = await Assert.That(Files(Path.Combine(dir, "pages")).Length).IsEqualTo(2);

            NewStore().Initialize(dir);

            _ = await Assert.That(Files(Path.Combine(dir, "pages")).Length).IsEqualTo(0);
            _ = await Assert.That(File.Exists(Path.Combine(dir, StaticPageStore.MarkerName))).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public async Task Write_ThenRead_ReturnsTheSameBytes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        try
        {
            var store = NewStore();
            store.Initialize(dir);

            await store.TryWriteAsync("c", "/docs/guide", Html, store.Generation, ct);

            _ = await Assert.That(await store.TryReadAsync("c", "/docs/guide", ct)).IsEquivalentTo(Html);
            _ = await Assert.That(await store.TryReadAsync("c", "/docs/other", ct)).IsNull();
            _ = await Assert.That(File.Exists(Path.Combine(dir, "pages", "c", "docs", "guide", "index.html"))).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    [Arguments("/../evil")]
    [Arguments("/a/../../evil")]
    [Arguments("/a/./b")]
    [Arguments("/a\\..\\evil")]
    [Arguments("/a%2F..%2Fevil/..")]
    [Arguments("/..")]
    [Arguments("//evil")]
    [Arguments("evil")]
    [Arguments("/a/b:c")]
    [Arguments("/con")]
    public async Task Write_HostileAddress_WritesNothingOutsideTheStore(string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var parent = NewDir();
        try
        {
            var target = Path.Combine(parent, "store");
            var store = NewStore();
            store.Initialize(target);

            await store.TryWriteAsync("c", address, Html, store.Generation, ct);

            var all = Files(parent).Select(f => Path.GetRelativePath(parent, f)).ToList();
            _ = await Assert
                .That(
                    all.Where(f =>
                            !f.StartsWith("store" + Path.DirectorySeparatorChar + "pages", StringComparison.Ordinal)
                        )
                        .Count()
                )
                .IsEqualTo(1); // only the marker
            _ = await Assert.That(await store.TryReadAsync("c", address, ct)).IsNull();
        }
        finally
        {
            Directory.Delete(parent, true);
        }
    }

    [Test]
    public async Task Write_ThroughASymbolicLinkInsideTheStore_WritesNothingOutside(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        var outside = NewDir();
        try
        {
            var store = NewStore();
            store.Initialize(dir);
            _ = Directory.CreateSymbolicLink(Path.Combine(dir, "pages", "c"), outside);

            await store.TryWriteAsync("c", "/about", Html, store.Generation, ct);

            _ = await Assert.That(Files(outside).Length).IsEqualTo(0);
            _ = await Assert.That(Directory.EnumerateFileSystemEntries(outside).Any()).IsFalse();
        }
        finally
        {
            Directory.Delete(dir, true);
            Directory.Delete(outside, true);
        }
    }

    [Test]
    public async Task Write_AfterAChange_IsDropped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        try
        {
            var store = NewStore();
            store.Initialize(dir);
            var started = store.Generation;
            store.Clear();

            await store.TryWriteAsync("c", "/about", Html, started, ct);

            _ = await Assert.That(Files(Path.Combine(dir, "pages")).Length).IsEqualTo(0);
            _ = await Assert.That(store.Count).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public async Task Clear_RemovesEveryFileAndKeepsTheMarker(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        try
        {
            var store = NewStore();
            store.Initialize(dir);
            await store.TryWriteAsync("c", "/a", Html, store.Generation, ct);
            await store.TryWriteAsync("c", "/b/c", Html, store.Generation, ct);

            store.Clear();

            _ = await Assert.That(Files(Path.Combine(dir, "pages")).Length).IsEqualTo(0);
            _ = await Assert.That(await store.TryReadAsync("c", "/a", ct)).IsNull();
            _ = await Assert.That(File.Exists(Path.Combine(dir, StaticPageStore.MarkerName))).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public async Task Clear_WithALinkInsideTheStore_RemovesTheLinkAndNeverTheTarget(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        var outside = NewDir();
        try
        {
            var store = NewStore();
            store.Initialize(dir);
            var victim = Path.Combine(outside, "victim.txt");
            await File.WriteAllTextAsync(victim, "keep", ct);
            _ = Directory.CreateSymbolicLink(Path.Combine(dir, "pages", "c"), outside);

            store.Clear();

            _ = await Assert.That(File.Exists(victim)).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, true);
            Directory.Delete(outside, true);
        }
    }

    [Test]
    public async Task Write_ConcurrentWritersOfOneAddress_LeaveOneCompleteFileAndNoTemporaryFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        try
        {
            var store = NewStore();
            store.Initialize(dir);
            var bodies = Enumerable
                .Range(0, 24)
                .Select(i => Encoding.UTF8.GetBytes(new string((char)('a' + i), 200_000)))
                .ToList();

            await Task.WhenAll(
                bodies.Select(b =>
                    Task.Run(() => store.TryWriteAsync("c", "/about", b, store.Generation, ct).AsTask(), ct)
                )
            );

            var files = Files(Path.Combine(dir, "pages"));
            _ = await Assert.That(files.Length).IsEqualTo(1);
            var content = await File.ReadAllBytesAsync(files[0], ct);
            _ = await Assert.That(bodies.Any(b => b.AsSpan().SequenceEqual(content))).IsTrue();
            _ = await Assert.That(await store.TryReadAsync("c", "/about", ct)).IsEquivalentTo(content);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public async Task Write_BeyondTheFileBound_IsSkipped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        try
        {
            var store = NewStore(o => o.StaticOnDemand.MaxFiles = 2);
            store.Initialize(dir);

            foreach (var name in new[] { "/a", "/b", "/c" })
            {
                await store.TryWriteAsync("c", name, Html, store.Generation, ct);
            }

            _ = await Assert.That(store.Count).IsEqualTo(2);
            _ = await Assert.That(await store.TryReadAsync("c", "/c", ct)).IsNull();
            // Replacing a stored page stays possible.
            await store.TryWriteAsync("c", "/a", Html, store.Generation, ct);
            _ = await Assert.That(await store.TryReadAsync("c", "/a", ct)).IsEquivalentTo(Html);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public async Task Write_BeyondTheByteBound_IsSkipped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        try
        {
            var store = NewStore(o => o.StaticOnDemand.MaxBytes = Html.Length * 2L);
            store.Initialize(dir);

            foreach (var name in new[] { "/a", "/b", "/c" })
            {
                await store.TryWriteAsync("c", name, Html, store.Generation, ct);
            }

            _ = await Assert.That(store.Count).IsEqualTo(2);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public async Task Read_FileChangedBehindTheBack_IsNotServed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        try
        {
            var store = NewStore();
            store.Initialize(dir);
            await store.TryWriteAsync("c", "/about", Html, store.Generation, ct);
            await File.WriteAllTextAsync(
                Path.Combine(dir, "pages", "c", "about", "index.html"),
                "<script>x</script>",
                ct
            );

            _ = await Assert.That(await store.TryReadAsync("c", "/about", ct)).IsNull();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public async Task Store_WithADisabledPageCache_IsInactive(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = NewDir();
        try
        {
            var store = NewStore(o => o.PageCacheDuration = TimeSpan.Zero);
            store.Initialize(dir);

            await store.TryWriteAsync("c", "/about", Html, store.Generation, ct);

            _ = await Assert.That(store.IsActive).IsFalse();
            _ = await Assert.That(Files(Path.Combine(dir, "pages")).Length).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
