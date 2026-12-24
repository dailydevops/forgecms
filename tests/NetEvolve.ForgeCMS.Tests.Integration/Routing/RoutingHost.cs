namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;
using NetEvolve.ForgeCMS.Theming;
using NetEvolve.Pulse;
using NetEvolve.Pulse.Extensibility;

/// <summary>A test host: ForgeCMS on a test server with the in-memory stores and the test theme.</summary>
internal sealed class RoutingHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private RoutingHost(WebApplication app, RoutingHostParts parts)
    {
        _app = app;
        Parts = parts;
    }

    internal RoutingHostParts Parts { get; }

    internal IServiceProvider Services => _app.Services;

    internal static async Task<RoutingHost> StartAsync(
        IReadOnlyList<CollectionDefinition> collections,
        IReadOnlyList<SeedPage> pages,
        Action<ForgeCmsOptions>? options = null,
        Action<IServiceCollection>? services = null,
        Action<WebApplication>? endpoints = null,
        IReadOnlyList<SiteLanguage>? languages = null,
        MissingTranslationMode missing = MissingTranslationMode.Fallback,
        bool searchIndexBuild = false,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parts = new RoutingHostParts(collections, pages, languages, missing);
        foreach (var item in parts.Items)
        {
            _ = await parts.Store.SaveAsync(item, null, cancellationToken);
        }

        var builder = WebApplication.CreateBuilder();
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
        services?.Invoke(builder.Services);
        // The background build of the search index reads the route index at start; the tests of this host count
        // the calls a request makes, so the index is not built here (its own tests start it explicitly).
        if (!searchIndexBuild)
        {
            _ = builder.Services.WithoutSearchIndexBuild();
        }

        var app = builder.Build();
        endpoints?.Invoke(app);
        _ = app.MapForgeCms();
        await app.StartAsync(cancellationToken);
        // The publishing scheduler evaluates the route index in the background at start and the in-memory index rebuilds
        // in place then: a request that arrives meanwhile would find no routes (a 404 on a slow machine).
        if (ReferenceEquals(app.Services.GetService<IContentRouteIndex>(), parts.CountingIndex))
        {
            await parts.CountingIndex.WaitForFirstEvaluationAsync(cancellationToken);
        }

        return new RoutingHost(app, parts);
    }

    /// <summary>Sends a raw request; the path is set as given, without any URI normalization.</summary>
    internal async Task<RoutingResponse> SendAsync(
        string method,
        string path,
        string query = "",
        Action<IHeaderDictionary>? headers = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var context = await _app.GetTestServer()
            .SendAsync(
                c =>
                {
                    c.Request.Method = method;
                    c.Request.Path = new PathString(path);
                    c.Request.QueryString = new QueryString(query.Length > 0 && query[0] != '?' ? "?" + query : query);
                    headers?.Invoke(c.Request.Headers);
                },
                cancellationToken
            );
        using var reader = new StreamReader(context.Response.Body);
        var body = await reader.ReadToEndAsync(cancellationToken);
        return new RoutingResponse(context.Response.StatusCode, context.Response.Headers, body);
    }

    internal Task<RoutingResponse> GetAsync(
        string path,
        string query = "",
        Action<IHeaderDictionary>? headers = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("GET", path, query, headers, cancellationToken);

    /// <summary>Publishes a change event the way the save handlers do.</summary>
    internal async Task PublishAsync<TEvent>(TEvent message, CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var scope = _app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IMediator>().PublishAsync(message, cancellationToken);
    }

    /// <summary>Saves a new body for a seeded item and returns the item, without publishing a change event.</summary>
    internal async Task<ContentItem> UpdateBodyAsync(string path, string body, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var current = (await Parts.Store.GetAsync(new ContentPath(path), cancellationToken))!;
        return await Parts.Store.SaveAsync(current with { Body = body }, current.Version, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
