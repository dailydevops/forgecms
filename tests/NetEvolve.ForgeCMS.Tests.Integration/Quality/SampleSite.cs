namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using Aspire.Hosting.Testing;
using NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;
using TUnit.Core.Interfaces;

/// <summary>The sample site with its own content (<c>samples/ForgeCMS.Sample/content</c>) in Production, the target of the budgets.</summary>
public class SampleSite : IAsyncInitializer, IAsyncDisposable
{
    private readonly E2ESite _site;

    public SampleSite()
        : this("Production") { }

    /// <summary>A sample site in the given environment (see <see cref="DiagramSite"/>).</summary>
    private protected SampleSite(
        string environment,
        IReadOnlyDictionary<string, string>? environmentVariables = null
    ) => _site = new E2ESite(environment, Seed, environmentVariables);

    internal Uri Address => _site.Address;

    internal Aspire.Hosting.DistributedApplication App => _site.App;

    /// <summary>Waits until the <c>kroki</c> container of the AppHost answers its health address (it starts with the AppHost, not before the sample).</summary>
    internal async Task WaitForKrokiAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromMinutes(5));
        await App
            .ResourceNotifications.WaitForResourceAsync(
                "kroki",
                Aspire.Hosting.ApplicationModel.KnownResourceStates.Running,
                limit.Token
            )
            .ConfigureAwait(false);
        var health = new Uri(App.GetEndpoint("kroki", "http"), "/health");
        using var client = new HttpClient();
        var ready = await E2ESite
            .EventuallyAsync(
                async () =>
                {
                    try
                    {
                        using var response = await client.GetAsync(health, limit.Token).ConfigureAwait(false);
                        return response.IsSuccessStatusCode;
                    }
                    catch (HttpRequestException)
                    {
                        return false;
                    }
                },
                TimeSpan.FromMinutes(2),
                limit.Token
            )
            .ConfigureAwait(false);
        if (!ready)
        {
            throw new TimeoutException($"Kroki did not answer {health} within 2 minutes.");
        }
    }

    public Task InitializeAsync() => _site.StartAsync(CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        await _site.DisposeAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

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
