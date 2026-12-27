namespace NetEvolve.ForgeCMS.Tests.Unit.Build;

using System.Diagnostics;
using System.IO.Compression;

public class ThemePackageTests
{
    private const string Theme = "NetEvolve.ForgeCMS.Theme.Default";

    // Like the admin package: without the packing line in the project file "dotnet pack" packs no static web assets.
    [Test]
    public async Task ThemePackage_ContainsEveryFileOfWwwroot(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = PackSources.FindRepositoryRoot();
        var work = Path.Combine(Path.GetTempPath(), "forgecms-pack-" + Guid.NewGuid().ToString("N"));
        var output = Path.Combine(work, "out");
        try
        {
            await PackAsync(root, work, output, cancellationToken);

            var package = Directory.GetFiles(output, Theme + ".*.nupkg").Single();
            using var archive = await ZipFile.OpenReadAsync(package, cancellationToken);
            var entries = archive.Entries.Select(e => e.FullName).ToHashSet(StringComparer.Ordinal);
            var wwwroot = Path.Combine(root, "src", Theme, "wwwroot");
            var files = Directory
                .EnumerateFiles(wwwroot, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(wwwroot, f).Replace('\\', '/'))
                .ToList();

            _ = await Assert.That(files).Contains("consent.js");
            foreach (var file in files)
            {
                _ = await Assert.That(entries).Contains("staticwebassets/" + file).Because(file);
            }
        }
        finally
        {
            if (Directory.Exists(work))
            {
                Directory.Delete(work, recursive: true);
            }
        }
    }

    // Packing must not touch the checkout's obj/bin folders: other builds of the checkout write there (MSB3026).
    [Test]
    public async Task ThemePackage_LeavesCheckoutObjAndBinUnchanged(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = PackSources.FindRepositoryRoot();
        var before = Snapshot(root);
        var work = Path.Combine(Path.GetTempPath(), "forgecms-pack-" + Guid.NewGuid().ToString("N"));
        try
        {
            await PackAsync(root, work, Path.Combine(work, "out"), cancellationToken);

            _ = await Assert.That(Snapshot(root)).IsEquivalentTo(before);
        }
        finally
        {
            if (Directory.Exists(work))
            {
                Directory.Delete(work, recursive: true);
            }
        }
    }

    // Packs a private copy of the theme and the project it references; the copy has no restore assets, so "dotnet pack" restores.
    private static async Task PackAsync(string root, string work, string output, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PackSources.CopySources(root, work, Theme, "NetEvolve.ForgeCMS.Abstractions");
        var project = Path.Combine(work, "src", Theme, Theme + ".csproj");
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "pack", project, "-o", output })
        {
            start.ArgumentList.Add(arg);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        using var process = Process.Start(start)!;
        var log = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var errors = process.StandardError.ReadToEndAsync(timeout.Token);
        await process.WaitForExitAsync(timeout.Token);
        _ = await Assert.That(process.ExitCode).IsEqualTo(0).Because(await log + await errors);
    }

    private static List<string> Snapshot(string root) =>
        [
            .. new DirectoryInfo(Path.Combine(root, "src"))
                .EnumerateFiles("*", SearchOption.AllDirectories)
                .Select(f => (Path: f.FullName.Replace('\\', '/'), f.LastWriteTimeUtc))
                .Where(f =>
                    f.Path.Contains("/obj/", StringComparison.Ordinal)
                    || f.Path.Contains("/bin/", StringComparison.Ordinal)
                )
                .OrderBy(f => f.Path, StringComparer.Ordinal)
                .Select(f => $"{f.Path}|{f.LastWriteTimeUtc.Ticks}"),
        ];
}
