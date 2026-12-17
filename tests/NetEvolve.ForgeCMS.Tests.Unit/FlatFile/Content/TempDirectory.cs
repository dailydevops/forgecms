namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Content;

/// <summary>A synthetic temporary directory below the system temp folder, removed on dispose.</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory() => Path = Directory.CreateTempSubdirectory("forgecms-tests-").FullName;

    public string Path { get; }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
