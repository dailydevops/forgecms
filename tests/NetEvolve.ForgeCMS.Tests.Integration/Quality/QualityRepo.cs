namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

/// <summary>Finds files of the repository from the test output (the tests run from <c>bin/</c>, the sample files stay in the source tree).</summary>
internal static class QualityRepo
{
    internal static string Root { get; } = FindRoot();

    internal static string Sample(string name) => File.ReadAllText(Path.Combine(Folder, "Samples", name));

    internal static string Folder => Path.Combine(Root, "tests", "NetEvolve.ForgeCMS.Tests.Integration", "Quality");

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ForgeCMS.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("ForgeCMS.slnx was not found above " + AppContext.BaseDirectory);
    }
}
