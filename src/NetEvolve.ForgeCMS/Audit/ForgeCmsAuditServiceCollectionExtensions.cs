namespace NetEvolve.ForgeCMS.Audit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

internal static class ForgeCmsAuditServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeAudit(this IServiceCollection services)
    {
        // Only a fallback: a store the host registered, before or after, is the one that is used.
        services.TryAddSingleton<IAuditStore, InMemoryAuditStore>();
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
