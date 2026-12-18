namespace NetEvolve.ForgeCMS.StaticOnDemand;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Export;

/// <summary>Validates the target directory and prepares the store at start. A wrong directory stops the host.</summary>
internal sealed partial class StaticPageStartup(
    IOptions<ForgeCmsOptions> options,
    StaticPageStore store,
    IServiceProvider provider,
    ILogger<StaticPageStartup> logger
) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(options.Value.StaticOnDemand.Directory))
        {
            return Task.CompletedTask;
        }

        var environment = provider.GetRequiredService<IHostEnvironment>();
        var configuration = provider.GetRequiredService<IConfiguration>();
        // Development HTML (reload script, other keys) must never reach files that a production start could serve.
        if (environment.IsDevelopment())
        {
            LogDevelopment(logger);
            return Task.CompletedTask;
        }

        store.Initialize(
            OutputDirectoryGuard.Validate(
                options.Value.StaticOnDemand.Directory,
                "static on demand directory",
                "Static on demand",
                configuration,
                environment,
                provider,
                nameof(StaticOnDemandOptions.Directory),
                WebRoots(environment),
                rejectLinkedPath: true
            )
        );
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // The web root as the host configured it, and the default one even if the folder does not exist yet.
    private IEnumerable<string> WebRoots(IHostEnvironment environment)
    {
        yield return Path.Combine(environment.ContentRootPath, "wwwroot");
        if (
            provider.GetService(typeof(IWebHostEnvironment)) is IWebHostEnvironment { WebRootPath: { Length: > 0 } web }
        )
        {
            yield return web;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Static on demand is configured but switched off in the Development environment."
    )]
    private static partial void LogDevelopment(ILogger logger);
}
