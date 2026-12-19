namespace NetEvolve.ForgeCMS.Benchmarks.Support;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

/// <summary>An in-process site (flat-file store, default theme) requested over HTTP on a test server: the public path as a black box.</summary>
internal sealed class BenchmarkSite : IDisposable
{
    private readonly WebApplication _app;
    private readonly string _auditDirectory = BenchmarkContent.NewTempRoot();

    private BenchmarkSite(string contentRoot, bool pageCache)
    {
        var builder = WebApplication.CreateBuilder();
        _ = builder.WebHost.UseTestServer();
        _ = builder.Logging.ClearProviders();
        _ = builder
            .Services.AddForgeCms(o =>
            {
                o.Audit.DataDirectory = _auditDirectory;
                // A duration that is not positive disables the page cache, so every request renders.
                o.PageCacheDuration = pageCache ? null : TimeSpan.Zero;
            })
            .AddFlatFileStore(o =>
            {
                o.ContentRoot = contentRoot;
                o.WatchForChanges = false;
            })
            .AddForgeCmsTheme<DefaultTheme>();
        _app = builder.Build();
        _ = _app.MapForgeCms();
        _app.StartAsync().GetAwaiter().GetResult();
        Client = _app.GetTestClient();
    }

    /// <summary>Gets the client of the test server.</summary>
    internal HttpClient Client { get; }

    /// <summary>Gets the services of the site.</summary>
    internal IServiceProvider Services => _app.Services;

    /// <summary>Starts a site.</summary>
    /// <param name="contentRoot">The content root.</param>
    /// <param name="pageCache">Whether the page cache is on.</param>
    /// <returns>The running site.</returns>
    internal static BenchmarkSite Start(string contentRoot, bool pageCache) => new(contentRoot, pageCache);

    /// <summary>Requests an address and reads the body; fails when the status is not 200.</summary>
    /// <param name="path">The relative address.</param>
    /// <returns>The body.</returns>
    internal string Get(string path)
    {
        using var response = Client.GetAsync(new Uri(path, UriKind.Relative)).GetAwaiter().GetResult();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"{path} answered {(int)response.StatusCode} (Location: {response.Headers.Location})."
            );
        }

        return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Client.Dispose();
        _app.StopAsync().GetAwaiter().GetResult();
        _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        BenchmarkContent.Delete(_auditDirectory);
    }
}
