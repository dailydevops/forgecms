namespace NetEvolve.ForgeCMS.Tests.Integration.Http;

using System.IO.Compression;
using System.Security.Claims;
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
using NetEvolve.ForgeCMS.Http;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;
using NetEvolve.ForgeCMS.Theming;

/// <summary>A test host with the ForgeCMS compression at the start of the pipeline and raw response bytes.</summary>
internal sealed class HttpHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private HttpHost(WebApplication app) => _app = app;

    internal IServiceProvider Services => _app.Services;

    internal static async Task<HttpHost> StartAsync(
        Action<WebApplication>? endpoints = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parts = new RoutingHostParts(StandardSite.Collections(), StandardSite.Pages());
        foreach (var item in parts.Items)
        {
            _ = await parts.Store.SaveAsync(item, null, cancellationToken);
        }

        var builder = WebApplication.CreateBuilder();
        _ = builder.WebHost.UseTestServer();
        _ = builder.Logging.ClearProviders();
        _ = builder
            .Services.AddSingleton<IContentStore>(parts.CountingStore)
            .AddSingleton<IAssetStore>(new InMemoryAssetStore())
            .AddSingleton<IContentRouteIndex>(parts.CountingIndex)
            .AddSingleton<ISiteConfigurationProvider>(parts.Configuration)
            .AddSingleton(parts.Counter);
        _ = builder.Services.AddForgeCms().AddForgeCmsTheme<TestTheme>();

        var app = builder.Build();
        // Test-only: a request header decides whether the caller counts as signed in.
        _ = app.Use(
            (context, next) =>
            {
                if (context.Request.Headers.ContainsKey("X-Test-User"))
                {
                    context.User = new ClaimsPrincipal(new ClaimsIdentity("test"));
                }

                return next(context);
            }
        );
        _ = app.UseForgeCmsCompression();
        endpoints?.Invoke(app);
        _ = app.MapForgeCms();
        await app.StartAsync(cancellationToken);
        return new HttpHost(app);
    }

    internal async Task<HttpResult> SendAsync(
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
                    c.Request.Path = new PathString(path);
                    headers?.Invoke(c.Request.Headers);
                },
                cancellationToken
            );
        using var buffer = new MemoryStream();
        await context.Response.Body.CopyToAsync(buffer, cancellationToken);
        return new HttpResult(context.Response.StatusCode, context.Response.Headers, buffer.ToArray());
    }

    internal Task<HttpResult> GetAsync(
        string path,
        string? acceptEncoding = "gzip, br",
        Action<IHeaderDictionary>? headers = null,
        CancellationToken cancellationToken = default
    ) =>
        SendAsync(
            "GET",
            path,
            h =>
            {
                if (acceptEncoding is not null)
                {
                    h.AcceptEncoding = acceptEncoding;
                }

                headers?.Invoke(h);
            },
            cancellationToken
        );

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
