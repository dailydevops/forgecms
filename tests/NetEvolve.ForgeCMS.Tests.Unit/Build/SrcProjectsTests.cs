namespace NetEvolve.ForgeCMS.Tests.Unit.Build;

public class SrcProjectsTests
{
    // Text-based like PackableProjectsTests: no MSBuild evaluation.
    [Test]
    public async Task EverySrcProject_IsInSolutionAndHasReadme(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = FindRepositoryRoot();
        var solution = await File.ReadAllTextAsync(Path.Combine(root, "ForgeCMS.slnx"), cancellationToken);
        var offenders = new List<string>();

        foreach (
            var project in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.csproj", SearchOption.AllDirectories)
        )
        {
            var relative = Path.GetRelativePath(root, project).Replace('\\', '/');
            if (
                relative.Contains("/obj/", StringComparison.Ordinal)
                || relative.Contains("/bin/", StringComparison.Ordinal)
            )
            {
                continue;
            }

            if (!solution.Contains($"Path=\"{relative}\"", StringComparison.Ordinal))
            {
                offenders.Add($"{relative}: not in ForgeCMS.slnx");
            }

            if (!File.Exists(Path.Combine(Path.GetDirectoryName(project)!, "README.md")))
            {
                offenders.Add($"{relative}: no README.md");
            }
        }

        _ = await Assert.That(offenders).IsEmpty();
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
