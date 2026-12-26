namespace NetEvolve.ForgeCMS.Tests.Unit.Build;

using System.Diagnostics;
using System.IO.Compression;

public class ThemePackageTests
{
    // Like the admin package: without the packing line in the project file "dotnet pack" packs no static web assets.
    [Test]
    public async Task ThemePackage_ContainsEveryFileOfWwwroot(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = FindRepositoryRoot();
        var output = Path.Combine(Path.GetTempPath(), "forgecms-pack-" + Guid.NewGuid().ToString("N"));
        try
        {
            var directory = Path.Combine(root, "src", "NetEvolve.ForgeCMS.Theme.Default");
            var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (
                var arg in new[]
                {
                    "pack",
                    Path.Combine(directory, "NetEvolve.ForgeCMS.Theme.Default.csproj"),
                    "--no-restore",
                    "-o",
                    output,
                }
            )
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

            var package = Directory.GetFiles(output, "NetEvolve.ForgeCMS.Theme.Default.*.nupkg").Single();
            using var archive = await ZipFile.OpenReadAsync(package, cancellationToken);
            var entries = archive.Entries.Select(e => e.FullName).ToHashSet(StringComparer.Ordinal);
            var wwwroot = Path.Combine(directory, "wwwroot");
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
            if (Directory.Exists(output))
            {
                Directory.Delete(output, recursive: true);
            }
        }
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ForgeCMS.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("ForgeCMS.slnx not found above the test output.");
    }
}
