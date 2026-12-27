namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;
using TUnit.Core.Interfaces;

/// <summary>The sample site with its own content (<c>samples/ForgeCMS.Sample/content</c>) in Production, the target of the budgets.</summary>
public sealed class SampleSite : IAsyncInitializer, IAsyncDisposable
{
    private readonly E2ESite _site = new("Production", Seed);

    internal Uri Address => _site.Address;

    public Task InitializeAsync() => _site.StartAsync(CancellationToken.None);

    public ValueTask DisposeAsync() => _site.DisposeAsync();

    // Replaces the default end-to-end tree with the sample's own content.
    private static void Seed(string root)
    {
        Directory.Delete(root, recursive: true);
        CopyDirectory(Path.Combine(QualityRepo.Root, "samples", "ForgeCMS.Sample", "content"), root);
    }

    private static void CopyDirectory(string source, string target)
    {
        _ = Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }
}
