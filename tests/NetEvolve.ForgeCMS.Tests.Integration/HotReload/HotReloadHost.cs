namespace NetEvolve.ForgeCMS.Tests.Integration.HotReload;

using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;
using NetEvolve.ForgeCMS.Theming;
using NetEvolve.Pulse;
using NetEvolve.Pulse.Extensibility;

/// <summary>A test host with ForgeCMS in a chosen hosting environment.</summary>
internal sealed class HotReloadHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private HotReloadHost(WebApplication app, LogCapture logs)
    {
        _app = app;
        Logs = logs;
        Client = app.GetTestServer().CreateClient();
    }

    internal LogCapture Logs { get; }

    internal HttpClient Client { get; }

    internal IServiceProvider Services => _app.Services;

    internal static async Task<HotReloadHost> StartAsync(
        string environment,
        Action<ForgeCmsOptions>? options = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parts = new RoutingHostParts(StandardSite.Collections(), StandardSite.Pages());
        foreach (var item in parts.Items)
        {
            _ = await parts.Store.SaveAsync(item, null, cancellationToken);
        }

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        _ = builder.WebHost.UseTestServer();
        _ = builder.Logging.ClearProviders();
        _ = builder.Logging.AddProvider(parts.Logs).SetMinimumLevel(LogLevel.Trace);
        _ = builder
            .Services.AddSingleton<IContentStore>(parts.CountingStore)
            .AddSingleton<IAssetStore>(new InMemoryAssetStore())
            .AddSingleton<IContentRouteIndex>(parts.CountingIndex)
            .AddSingleton<ISiteConfigurationProvider>(parts.Configuration)
            .AddSingleton(parts.Counter);
        _ = builder.Services.AddForgeCms(options).UseTempAuditDirectory().AddForgeCmsTheme<TestTheme>();

        var app = builder.Build();
        _ = app.MapForgeCms();
        await app.StartAsync(cancellationToken);
        return new HotReloadHost(app, parts.Logs);
    }

    /// <summary>Publishes a change event the way the save handlers do.</summary>
    internal async Task PublishAsync<TEvent>(TEvent message, CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var scope = _app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IMediator>().PublishAsync(message, cancellationToken);
    }

    internal Task StopAsync(CancellationToken cancellationToken) => _app.StopAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
