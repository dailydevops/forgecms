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
            _ = await PackAsync(root, work, output, cancellationToken);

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
    // Only this pack's own output is observed (shared folders are written by concurrent builds): every project it built
    // must report an output below the private copy, none below the checkout, and the copy must hold the build output.
    [Test]
    public async Task ThemePackage_BuildsOnlyInPrivateCopy(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = PackSources.FindRepositoryRoot();
        var work = Path.Combine(Path.GetTempPath(), "forgecms-pack-" + Guid.NewGuid().ToString("N"));
        try
        {
            var log = await PackAsync(root, work, Path.Combine(work, "out"), cancellationToken);

            var checkoutSrc = Path.Combine(root, "src");
            var privateSrc = Path.Combine(work, "src");
            _ = await Assert.That(log).DoesNotContain(checkoutSrc);
            foreach (var project in new[] { Theme, "NetEvolve.ForgeCMS.Abstractions" })
            {
                _ = await Assert.That(log).Contains(Path.Combine(privateSrc, project, "bin")).Because(project);
                _ = await Assert
                    .That(File.Exists(Path.Combine(privateSrc, project, "obj", "project.assets.json")))
                    .IsTrue()
                    .Because(project);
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

    // Packs a private copy of the theme and the project it references; the copy has no restore assets, so "dotnet pack" restores.
    private static async Task<string> PackAsync(
        string root,
        string work,
        string output,
        CancellationToken cancellationToken
    )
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
        var text = await log + await errors;
        _ = await Assert.That(process.ExitCode).IsEqualTo(0).Because(text);
        return text;
    }
}
