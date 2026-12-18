namespace NetEvolve.ForgeCMS.Audit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.Pulse.Extensibility;

internal static class ForgeCmsAuditServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeAudit(this IServiceCollection services)
    {
        // The file store is the default; a store the host registered, before or after, is the one that is used.
        services.TryAddSingleton<IAuditStore, FileAuditStore>();
        // Validates the mandatory directory at start; the directory is protected: no export or cache may write into it.
        services.TryAddEnumerable([
            ServiceDescriptor.Singleton<IHostedService, AuditStartup>(),
            ServiceDescriptor.Singleton<IProtectedDirectoryProvider, AuditProtectedDirectoryProvider>(),
        ]);
        services.TryAddSingleton(TimeProvider.System);
        // The recorder keeps no state, so one instance per event type is enough.
        services.TryAddEnumerable([
            ServiceDescriptor.Singleton<IEventHandler<ContentChanged>, AuditRecorder>(),
            ServiceDescriptor.Singleton<IEventHandler<AssetChanged>, AuditRecorder>(),
            ServiceDescriptor.Singleton<IEventHandler<SiteConfigurationChanged>, AuditRecorder>(),
        ]);
        return services;
    }
}
