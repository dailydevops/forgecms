namespace NetEvolve.ForgeCMS.Tests.Unit.Build;

public class PackableProjectsTests
{
    // The imported NetEvolve defaults pack every non-test project on build, so only src/ may leave
    // GeneratePackageOnBuild at its default. Evaluating MSBuild is too slow for a unit test: this checks the files.
    [Test]
    public async Task ProjectsOutsideSrc_OptOutOfPacking()
    {
        var root = FindRepositoryRoot();
        var offenders = new List<string>();

        foreach (var project in Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, project).Replace('\\', '/');
            if (
                relative.StartsWith("src/", StringComparison.Ordinal)
                || relative.StartsWith("tests/", StringComparison.Ordinal)
                || relative.StartsWith(".claude/", StringComparison.Ordinal)
                || relative.Contains("/obj/", StringComparison.Ordinal)
                || relative.Contains("/bin/", StringComparison.Ordinal)
            )
            {
                continue;
            }

            if (!OptsOut(project, root))
            {
                offenders.Add(relative);
            }
        }

        _ = await Assert.That(offenders).IsEmpty();
    }

    private static bool OptsOut(string project, string root)
    {
        const string OptOut = "<GeneratePackageOnBuild>false</GeneratePackageOnBuild>";
        var files = new List<string> { project };
        for (
            var dir = Path.GetDirectoryName(project);
            dir is not null && dir.Length > root.Length;
            dir = Path.GetDirectoryName(dir)
        )
        {
            files.Add(Path.Combine(dir, "Directory.Build.targets"));
        }

        return files.Exists(f => File.Exists(f) && File.ReadAllText(f).Contains(OptOut, StringComparison.Ordinal));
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
