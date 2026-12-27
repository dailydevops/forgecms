namespace NetEvolve.ForgeCMS.Tests.Unit.Build;

using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

public class StaticWebAssetPackageTests
{
    // "dotnet pack" of a project with GeneratePackageOnBuild (set by the imported NetEvolve defaults) once produced a
    // package whose static web asset manifest listed files that were not in the archive.
    [Test]
    public async Task AdminPackage_ContainsEveryStaticWebAssetItsManifestLists(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = PackSources.FindRepositoryRoot();
        var work = Path.Combine(Path.GetTempPath(), "forgecms-pack-" + Guid.NewGuid().ToString("N"));
        var output = Path.Combine(work, "out");
        try
        {
            // Packs a private copy of the sources: "dotnet pack" builds the referenced projects, and building in the shared
            // obj/bin folders collides with other builds of the checkout (MSB3026).
            PackSources.CopySources(root, work);
            var project = Path.Combine(work, "src", "NetEvolve.ForgeCMS.Admin", "NetEvolve.ForgeCMS.Admin.csproj");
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

            var package = Directory.GetFiles(output, "NetEvolve.ForgeCMS.Admin.*.nupkg").Single();
            using var archive = await ZipFile.OpenReadAsync(package, cancellationToken);
            var entries = archive.Entries.Select(e => e.FullName).ToHashSet(StringComparer.Ordinal);
            var manifest = archive.GetEntry("build/NetEvolve.ForgeCMS.Admin.PackageAssets.json")!;
            using var stream = await manifest.OpenAsync(cancellationToken);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var listed = json.RootElement.GetProperty("Assets").EnumerateObject().Select(a => a.Name).ToList();

            _ = await Assert.That(listed).IsNotEmpty();
            _ = await Assert.That(listed.Where(a => !entries.Contains(a))).IsEmpty();
        }
        finally
        {
            if (Directory.Exists(work))
            {
                Directory.Delete(work, recursive: true);
            }
        }
    }
}
