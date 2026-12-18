namespace NetEvolve.ForgeCMS.Tests.Integration.SecurityHeaders;

using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.SecurityHeaders;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;
using NetEvolve.ForgeCMS.Theming;

/// <summary>A minimal test host with the security headers at the start of the pipeline.</summary>
internal sealed class SecurityHeadersHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private SecurityHeadersHost(WebApplication app, LogCapture logs)
    {
        _app = app;
        Logs = logs;
    }

    internal LogCapture Logs { get; }

    internal static async Task<SecurityHeadersHost> StartAsync(
        Action<SecurityHeaderOptions>? options = null,
        Action<WebApplication>? pipeline = null,
        string environment = "Production",
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var logs = new LogCapture();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        _ = builder.WebHost.UseTestServer();
        _ = builder.Logging.ClearProviders();
        _ = builder.Logging.AddProvider(logs).SetMinimumLevel(LogLevel.Trace);
        _ = builder.Host.UseDefaultServiceProvider(o => o.ValidateOnBuild = o.ValidateScopes = false);
        _ = builder.Services.AddForgeCms().UseTempAuditDirectory().AddForgeCmsTheme<TestTheme>();
        if (options is not null)
        {
            _ = builder.Services.Configure(options);
        }

        var app = builder.Build();
        _ = app.UseForgeCmsSecurityHeaders();
        pipeline?.Invoke(app);
        await app.StartAsync(cancellationToken);
        return new SecurityHeadersHost(app, logs);
    }

    internal async Task<RoutingResponse> SendAsync(
        string method,
        string path,
        string scheme = "https",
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
                    c.Request.Scheme = scheme;
                    c.Request.Path = new PathString(path);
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

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
