namespace NetEvolve.ForgeCMS.Audit;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.ForgeCMS.Export;

/// <summary>
/// Validates the audit directory at start and prepares the file store. A missing or forbidden directory stops the host:
/// the audit log is mandatory and must never end up where the site serves or exports it.
/// </summary>
internal sealed class AuditStartup(IOptions<ForgeCmsOptions> options, IAuditStore store, IServiceProvider provider)
    : IHostedService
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
            new WithoutAuditProvider(provider),
            nameof(AuditOptions.DataDirectory),
            Guarded(environment)
        );
        if (store is FileAuditStore file)
        {
            file.Initialize(full);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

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

    /// <summary>
    /// The audit directory announces itself as protected, which must not refuse the audit directory itself: the guard
    /// sees the other providers only. A host without any other store still passes (a provider without directories).
    /// </summary>
    private sealed class WithoutAuditProvider(IServiceProvider inner) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(IEnumerable<IProtectedDirectoryProvider>)
                ? (IEnumerable<IProtectedDirectoryProvider>)
                    [
                        .. inner
                            .GetServices<IProtectedDirectoryProvider>()
                            .Where(p => p is not AuditProtectedDirectoryProvider),
                        new NoDirectories(),
                    ]
                : inner.GetService(serviceType);
    }

    private sealed class NoDirectories : IProtectedDirectoryProvider
    {
        public IReadOnlyCollection<string> GetProtectedDirectories() => [];
    }
}
