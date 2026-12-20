namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Storage;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;
using NetEvolve.ForgeCMS.Theming;

/// <summary>An application with the in-memory stores and the test theme, plus a temporary output directory.</summary>
internal sealed class ExportHost : IAsyncDisposable
{
    private ExportHost(WebApplication app, RoutingHostParts parts, string work)
    {
        App = app;
        Parts = parts;
        Work = work;
        Output = Path.Combine(work, "out");
    }

    internal WebApplication App { get; }

    internal RoutingHostParts Parts { get; }

    /// <summary>A per-test temporary directory; it is deleted on dispose.</summary>
    internal string Work { get; }

    internal string Output { get; }

    internal static async Task<ExportHost> StartAsync(
        IReadOnlyList<CollectionDefinition> collections,
        IReadOnlyList<SeedPage> pages,
        IReadOnlyDictionary<string, string?>? configuration = null,
        Action<IServiceCollection, RoutingHostParts>? configureServices = null,
        string? environment = null,
        bool serve = false,
        IReadOnlyList<SiteLanguage>? languages = null,
        MissingTranslationMode missing = MissingTranslationMode.Fallback,
        Action<string>? prepareWebRoot = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parts = new RoutingHostParts(collections, pages, languages, missing);
        foreach (var item in parts.Items)
        {
            _ = await parts.Store.SaveAsync(item, null, cancellationToken);
        }

        var work = Path.Combine(Path.GetTempPath(), "forgecms-export-" + Guid.NewGuid().ToString("N"));
        var webRoot = Path.Combine(work, "wwwroot");
        _ = Directory.CreateDirectory(webRoot);
        prepareWebRoot?.Invoke(webRoot);
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = environment, WebRootPath = webRoot }
        );
        if (serve)
        {
            _ = builder.WebHost.UseTestServer();
        }

        _ = builder.Logging.ClearProviders();
        _ = builder.Logging.AddProvider(parts.Logs).SetMinimumLevel(LogLevel.Trace);
        if (configuration is not null)
        {
            _ = builder.Configuration.AddInMemoryCollection(configuration);
        }

        _ = builder
            .Services.AddSingleton<IContentStore>(parts.Store)
            .AddSingleton<IAssetStore>(new InMemoryAssetStore())
            .AddSingleton<IContentRouteIndex>(parts.Index)
            .AddSingleton<ISiteConfigurationProvider>(parts.Configuration)
            .AddSingleton<IProtectedDirectoryProvider>(new InMemoryProtectedDirectoryProvider())
            .AddSingleton(parts.Counter);
        _ = builder.Services.AddForgeCms().UseTempAuditDirectory().AddForgeCmsTheme<TestTheme>();
        configureServices?.Invoke(builder.Services, parts);

        var app = builder.Build();
        if (serve)
        {
            _ = app.MapForgeCms();
            await app.StartAsync(cancellationToken);
        }

        return new ExportHost(app, parts, work);
    }

    internal static Task<ExportHost> StartStandardAsync(
        PagingStyle style = PagingStyle.Path,
        IReadOnlyList<SeedPage>? pages = null,
        IReadOnlyDictionary<string, string?>? configuration = null,
        Action<IServiceCollection, RoutingHostParts>? configureServices = null,
        string? environment = null,
        bool serve = false,
        CancellationToken cancellationToken = default
    ) =>
        StartAsync(
            StandardSite.Collections(style),
            pages ?? StandardSite.Pages(),
            configuration,
            configureServices,
            environment,
            serve,
            cancellationToken: cancellationToken
        );

    internal async Task<NetEvolve.ForgeCMS.Export.ExportResult> ExportAsync(
        bool overwrite = false,
        string? directory = null,
        CancellationToken cancellationToken = default
    ) =>
        await NetEvolve.ForgeCMS.Export.ForgeCmsExportExtensions.ExportForgeCmsAsync(
            App,
            directory ?? Output,
            overwrite,
            cancellationToken
        );

    internal IEnumerable<string> Warnings =>
        Parts.Logs.Entries.Where(e => e.Level == LogLevel.Warning).Select(e => e.Message);

    public async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        if (Directory.Exists(Work))
        {
            Directory.Delete(Work, true);
        }
    }
}
