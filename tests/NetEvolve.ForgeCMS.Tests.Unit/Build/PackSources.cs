namespace NetEvolve.ForgeCMS.Tests.Unit.Build;

// Shared by the pack tests: "dotnet pack" runs on a private copy of the sources, because building in the checkout's
// obj/bin folders collides with other builds of the checkout (MSB3026).
internal static class PackSources
{
    internal static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ForgeCMS.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("ForgeCMS.slnx not found above the test output.");
    }

    // Copies the shared build files and the given projects below src (all of src when none are given).
    internal static void CopySources(string root, string target, params string[] projects)
    {
        string[] shared = ["Directory.Build.props", "Directory.Packages.props", "global.json", "nuget.config"];
        foreach (var name in shared)
        {
            var file = Path.Combine(root, name);
            if (File.Exists(file))
            {
                _ = Directory.CreateDirectory(target);
                File.Copy(file, Path.Combine(target, name));
            }
        }

        if (projects.Length == 0)
        {
            CopyDirectory(Path.Combine(root, "src"), Path.Combine(target, "src"));
            return;
        }

        foreach (var project in projects)
        {
            CopyDirectory(Path.Combine(root, "src", project), Path.Combine(target, "src", project));
        }
    }

    internal static void CopyDirectory(string source, string target)
    {
        _ = Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        foreach (var directory in Directory.GetDirectories(source))
        {
            var name = Path.GetFileName(directory);
            // A copied node_modules breaks esbuild's platform check; the copy's own build runs npm ci.
            if (name is not ("bin" or "obj" or "node_modules"))
            {
                CopyDirectory(directory, Path.Combine(target, name));
            }
        }
    }
}
