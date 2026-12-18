namespace NetEvolve.ForgeCMS.Tests.Integration.StaticOnDemand;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.ForgeCMS.StaticOnDemand;

public class StaticOnDemandStartTests
{
    private sealed class FixedProvider(string directory) : IProtectedDirectoryProvider
    {
        public IReadOnlyCollection<string> GetProtectedDirectories() => [directory];
    }

    private static string NewWork() => Path.Combine(Path.GetTempPath(), "forgecms-sod-" + Guid.NewGuid().ToString("N"));

    private static async Task AssertRefusedAsync<TException>(
        string work,
        string store,
        Action<IServiceCollection>? services,
        CancellationToken ct
    )
        where TException : Exception
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert
            .That(async () =>
            {
                await using var host = await StaticHost.StartAsync(
                    work: work,
                    store: store,
                    services: services,
                    cancellationToken: ct
                );
            })
            .Throws<TException>();
    }

    private static void Cleanup(params string[] directories)
    {
        foreach (var directory in directories.Where(Directory.Exists))
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public async Task Directory_InsideTheContentRoot_StopsTheStart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var work = NewWork();
        try
        {
            await AssertRefusedAsync<ArgumentException>(work, Path.Combine(work, "app", "cache"), null, ct);
            _ = await Assert.That(Directory.Exists(Path.Combine(work, "app", "cache"))).IsFalse();
        }
        finally
        {
            Cleanup(work);
        }
    }

    [Test]
    public async Task Directory_IsTheWebRootOrInsideIt_StopsTheStart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var work = NewWork();
        try
        {
            // Inside the web root, and above it: both are refused, whatever the content root rule says.
            await AssertRefusedAsync<ArgumentException>(work, Path.Combine(work, "app", "wwwroot", "static"), null, ct);
            await AssertRefusedAsync<ArgumentException>(work, Path.Combine(work, "app", "wwwroot"), null, ct);
        }
        finally
        {
            Cleanup(work);
        }
    }

    [Test]
    public async Task Directory_InsideAProtectedDirectory_StopsTheStart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var work = NewWork();
        var protectedDir = Directory.CreateTempSubdirectory("forgecms-sod-prot-").FullName;
        try
        {
            await AssertRefusedAsync<ArgumentException>(
                work,
                Path.Combine(protectedDir, "cache"),
                s => s.AddSingleton<IProtectedDirectoryProvider>(new FixedProvider(protectedDir)),
                ct
            );
        }
        finally
        {
            Cleanup(work, protectedDir);
        }
    }

    [Test]
    public async Task Directory_WithoutAProtectedDirectoryProvider_StopsTheStart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var work = NewWork();
        try
        {
            await AssertRefusedAsync<InvalidOperationException>(
                work,
                Path.Combine(work, "store"),
                s => s.RemoveAll<IProtectedDirectoryProvider>(),
                ct
            );
        }
        finally
        {
            Cleanup(work);
        }
    }

    [Test]
    public async Task Directory_ThatIsASymbolicLink_OrBelowOne_StopsTheStart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var work = NewWork();
        var real = Directory.CreateTempSubdirectory("forgecms-sod-real-").FullName;
        try
        {
            _ = Directory.CreateDirectory(work);
            var link = Path.Combine(work, "link");
            _ = Directory.CreateSymbolicLink(link, real);

            await AssertRefusedAsync<ArgumentException>(work, link, null, ct);
            // Below a link: the real path is the target, and it must still be reachable only through the link rules.
            await AssertRefusedAsync<ArgumentException>(work, Path.Combine(link, "sub"), null, ct);
            _ = await Assert.That(Directory.EnumerateFileSystemEntries(real).Any()).IsFalse();
        }
        finally
        {
            Cleanup(work, real);
        }
    }

    [Test]
    public async Task Directory_WithAForgeCmsYaml_StopsTheStart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var work = NewWork();
        try
        {
            var store = Path.Combine(work, "store");
            _ = Directory.CreateDirectory(store);
            await File.WriteAllTextAsync(Path.Combine(store, "forgecms.yaml"), "title: x", ct);

            await AssertRefusedAsync<ArgumentException>(work, store, null, ct);

            _ = await Assert.That(File.Exists(Path.Combine(store, "forgecms.yaml"))).IsTrue();
        }
        finally
        {
            Cleanup(work);
        }
    }

    [Test]
    public async Task Directory_NotEmptyWithoutMarker_StopsTheStartAndKeepsEveryFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var work = NewWork();
        try
        {
            var store = Path.Combine(work, "store");
            _ = Directory.CreateDirectory(store);
            var foreign = Path.Combine(store, "holiday.jpg");
            await File.WriteAllTextAsync(foreign, "keep", ct);

            await AssertRefusedAsync<InvalidOperationException>(work, store, null, ct);

            _ = await Assert.That(File.Exists(foreign)).IsTrue();
        }
        finally
        {
            Cleanup(work);
        }
    }

    [Test]
    public async Task Directory_WithMarkerAndAForeignFile_StopsTheStartAndKeepsEveryFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var work = NewWork();
        try
        {
            var store = Path.Combine(work, "store");
            var page = Path.Combine(store, "pages", "c", "about");
            _ = Directory.CreateDirectory(page);
            await File.WriteAllTextAsync(
                Path.Combine(store, StaticPageStore.MarkerName),
                StaticPageStore.MarkerText,
                ct
            );
            await File.WriteAllTextAsync(Path.Combine(page, "index.html"), "<p>ours</p>", ct);
            var foreign = Path.Combine(page, "report.pdf");
            await File.WriteAllTextAsync(foreign, "keep", ct);

            await AssertRefusedAsync<InvalidOperationException>(work, store, null, ct);

            _ = await Assert.That(File.Exists(foreign)).IsTrue();
            _ = await Assert.That(File.Exists(Path.Combine(page, "index.html"))).IsTrue();
        }
        finally
        {
            Cleanup(work);
        }
    }

    [Test]
    public async Task Directory_EmptyOrMissing_StartsAndWritesTheMarker(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);

        _ = await Assert.That(File.Exists(Path.Combine(host.Store, StaticPageStore.MarkerName))).IsTrue();
        _ = await Assert.That(host.StoredFiles.Length).IsEqualTo(0);
    }
}
