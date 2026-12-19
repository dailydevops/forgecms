namespace NetEvolve.ForgeCMS.Tests.Integration.StaticOnDemand;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Storage;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Tests.Integration.Preview;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;
using NetEvolve.ForgeCMS.Theming;
using NetEvolve.Pulse;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// A test host with its own content root and web root below a temporary directory, so that the directory rules can be
/// tested. Headers <c>X-Test-User</c> (signed in) and <c>X-Test-Cookie</c> (the response sets a cookie) steer a request.
/// </summary>
internal sealed class StaticHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly bool _ownWork;

    private StaticHost(WebApplication app, RoutingHostParts parts, string work, bool ownWork = true)
    {
        _ownWork = ownWork;
        _app = app;
        Parts = parts;
        Work = work;
        Store = Path.Combine(work, "store");
    }

    internal RoutingHostParts Parts { get; }

    internal string Work { get; }

    internal string Store { get; }

    internal string ContentRoot => Path.Combine(Work, "app");

    internal string WebRoot => Path.Combine(Work, "app", "wwwroot");

    /// <summary>Gets the files below the stored pages, relative to them.</summary>
    internal string[] StoredFiles =>
        Directory.Exists(Path.Combine(Store, "pages"))
            ?
            [
                .. Directory
                    .EnumerateFiles(Path.Combine(Store, "pages"), "*", SearchOption.AllDirectories)
                    .Select(f => Path.GetRelativePath(Path.Combine(Store, "pages"), f).Replace('\\', '/')),
            ]
            : [];

    internal static async Task<StaticHost> StartAsync(
        Action<ForgeCmsOptions>? options = null,
        Action<IServiceCollection>? services = null,
        string? environment = null,
        string? work = null,
        string? store = null,
        IReadOnlyList<SeedPage>? pages = null,
        IReadOnlyList<SiteLanguage>? languages = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var ownWork = work is null;
        work ??= Path.Combine(Path.GetTempPath(), "forgecms-sod-" + Guid.NewGuid().ToString("N"));
        var parts = new RoutingHostParts(StandardSite.Collections(), pages ?? StandardSite.Pages(), languages);
        foreach (var item in parts.Items)
        {
            _ = await parts.Store.SaveAsync(item, null, cancellationToken);
        }

        var contentRoot = Path.Combine(work, "app");
        _ = Directory.CreateDirectory(Path.Combine(contentRoot, "wwwroot"));
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                EnvironmentName = environment,
                ContentRootPath = contentRoot,
                WebRootPath = Path.Combine(contentRoot, "wwwroot"),
            }
        );
        _ = builder.WebHost.UseTestServer();
        _ = builder.Logging.ClearProviders();
        _ = builder.Logging.AddProvider(parts.Logs).SetMinimumLevel(LogLevel.Trace);
        _ = builder
            .Services.AddSingleton<IContentStore>(parts.CountingStore)
            .AddSingleton<IAssetStore>(new InMemoryAssetStore())
            .AddSingleton<IContentRouteIndex>(parts.CountingIndex)
            .AddSingleton<ISiteConfigurationProvider>(parts.Configuration)
            .AddSingleton<IProtectedDirectoryProvider>(new InMemoryProtectedDirectoryProvider())
            .AddSingleton<IPreviewAuthorizer, TestPreviewAuthorizer>()
            .AddSingleton(parts.Counter);
        var target = store ?? Path.Combine(work, "store");
        _ = builder
            .Services.AddForgeCms(o =>
            {
                o.StaticOnDemand.Directory = target;
                options?.Invoke(o);
            })
            .UseTempAuditDirectory()
            .AddForgeCmsTheme<TestTheme>();
        services?.Invoke(builder.Services);

        var app = builder.Build();
        _ = app.Use(
            async (context, next) =>
            {
                if (context.Request.Headers.ContainsKey("X-Test-User"))
                {
                    context.User = new System.Security.Claims.ClaimsPrincipal(
                        new System.Security.Claims.ClaimsIdentity(
                            [new System.Security.Claims.Claim("name", "synthetic")],
                            "test"
                        )
                    );
                }

                if (context.Request.Headers.ContainsKey("X-Test-Cookie"))
                {
                    context.Response.Headers.Append("Set-Cookie", "synthetic=1; path=/");
                }

                await next(context);
            }
        );
        _ = app.MapForgeCms();
        try
        {
            await app.StartAsync(cancellationToken);
        }
        catch
        {
            await app.DisposeAsync();
            if (ownWork && Directory.Exists(work))
            {
                Directory.Delete(work, true);
            }

            throw;
        }

        return new StaticHost(app, parts, work, ownWork);
    }

    internal IServiceProvider Services => _app.Services;

    internal async Task<RoutingResponse> SendAsync(
        string method,
        string path,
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
                    var mark = path.IndexOf('?', StringComparison.Ordinal);
                    c.Request.Path = new PathString(mark < 0 ? path : path[..mark]);
                    c.Request.QueryString = mark < 0 ? QueryString.Empty : new QueryString(path[mark..]);
                    headers?.Invoke(c.Request.Headers);
                },
                cancellationToken
            );
        using var reader = new StreamReader(context.Response.Body);
        return new RoutingResponse(
            context.Response.StatusCode,
            context.Response.Headers,
            await reader.ReadToEndAsync(cancellationToken)
        );
    }

    internal Task<RoutingResponse> GetAsync(
        string path,
        Action<IHeaderDictionary>? headers = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("GET", path, headers, cancellationToken);

    /// <summary>Empties the page cache in memory only, so that the next request meets the files.</summary>
    internal async Task ForgetMemoryAsync(CancellationToken cancellationToken) =>
        await _app.Services.GetRequiredService<HybridCache>().RemoveByTagAsync("forge:all", cancellationToken);

    internal async Task PublishAsync<TEvent>(TEvent message, CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var scope = _app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IMediator>().PublishAsync(message, cancellationToken);
    }

    internal bool Warned(string text) =>
        Parts.Logs.Entries.Any(e => e.Level >= LogLevel.Warning && e.Message.Contains(text, StringComparison.Ordinal));

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
        if (_ownWork && Directory.Exists(Work))
        {
            Directory.Delete(Work, true);
        }
    }
}
