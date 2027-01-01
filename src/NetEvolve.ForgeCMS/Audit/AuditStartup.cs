namespace NetEvolve.ForgeCMS.Audit;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Export;

/// <summary>
/// Validates the audit directory at start and prepares the file store. A missing or forbidden directory stops the host:
/// the audit log is mandatory and must never end up where the site serves or exports it.
/// </summary>
internal sealed partial class AuditStartup(
    IOptions<ForgeCmsOptions> options,
    IAuditStore store,
    IServiceProvider provider
) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var audit = options.Value.Audit;
        if (string.IsNullOrWhiteSpace(audit.DataDirectory))
        {
            throw new InvalidOperationException(
                "The audit log needs a data directory: set ForgeCmsOptions.Audit.DataDirectory to a directory outside the content root and the web root."
            );
        }

        if (audit.RetentionMonths is < 1 or > AuditOptions.MaxRetentionMonths)
        {
            throw new InvalidOperationException(
                $"ForgeCmsOptions.Audit.RetentionMonths must be from 1 to {AuditOptions.MaxRetentionMonths}, or null to keep everything."
            );
        }

        var environment = provider.GetRequiredService<IHostEnvironment>();
        var full = OutputDirectoryGuard.Validate(
            audit.DataDirectory,
            "audit directory",
            "The audit log",
            provider.GetRequiredService<IConfiguration>(),
            environment,
            provider,
            nameof(AuditOptions.DataDirectory),
            Guarded(environment),
            isAuditDirectory: true
        );
        if (store is FileAuditStore file)
        {
            file.Initialize(full);
        }
        else if (
            audit.RetentionMonths is not null
            && store is not InMemoryAuditStore
            && provider.GetService<ILogger<AuditStartup>>() is { } logger
        )
        {
            LogRetentionIgnored(logger, store.GetType().Name);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Audit.RetentionMonths is not applied to the audit store '{Store}'; set the retention on that store."
    )]
    private static partial void LogRetentionIgnored(ILogger logger, string store);

    // The web root as the host configured it, the default one even if the folder does not exist yet, and the cache of static on demand.
    private List<string> Guarded(IHostEnvironment environment)
    {
        var guarded = new List<string> { Path.Combine(environment.ContentRootPath, "wwwroot") };
        if (provider.GetService<IWebHostEnvironment>() is { WebRootPath: { Length: > 0 } web })
        {
            guarded.Add(web);
        }

        if (options.Value.StaticOnDemand.Directory is { Length: > 0 } cache && !string.IsNullOrWhiteSpace(cache))
        {
            guarded.Add(Path.GetFullPath(cache));
        }

        return guarded;
    }
}
