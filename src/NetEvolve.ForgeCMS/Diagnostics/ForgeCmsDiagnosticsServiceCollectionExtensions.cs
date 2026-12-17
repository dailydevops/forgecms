namespace NetEvolve.ForgeCMS.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

internal static class ForgeCmsDiagnosticsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeDiagnostics(this IServiceCollection services)
    {
        services.TryAddSingleton<ContentDiagnosticsCollector>();
        services.TryAddSingleton<IContentDiagnostics>(sp => sp.GetRequiredService<ContentDiagnosticsCollector>());
        services.TryAddSingleton<IContentDiagnosticsSink>(sp => sp.GetRequiredService<ContentDiagnosticsCollector>());
        services.TryAddSingleton<ContentLinkChecker>();
        services.TryAddEnumerable([
            ServiceDescriptor.Singleton<IEventHandler<ContentChanged>, DiagnosticsRefresh>(),
            ServiceDescriptor.Singleton<IEventHandler<AssetChanged>, DiagnosticsRefresh>(),
            ServiceDescriptor.Singleton<IEventHandler<SiteConfigurationChanged>, DiagnosticsRefresh>(),
        ]);
        _ = services.AddHostedService<DiagnosticsRefresh>();
        return services;
    }
}
