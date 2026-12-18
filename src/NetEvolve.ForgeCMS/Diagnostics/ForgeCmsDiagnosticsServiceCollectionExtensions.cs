namespace NetEvolve.ForgeCMS.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

internal static class ForgeCmsDiagnosticsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeDiagnostics(this IServiceCollection services)
    {
        services.TryAddSingleton<ContentDiagnosticsCollector>();
        services.TryAddSingleton<IContentDiagnostics>(sp => sp.GetRequiredService<ContentDiagnosticsCollector>());
        services.TryAddSingleton<IContentDiagnosticsSink>(sp => sp.GetRequiredService<ContentDiagnosticsCollector>());
        services.TryAddSingleton<ContentLinkChecker>();
        services.TryAddSingleton<IAssetUsage>(sp => sp.GetRequiredService<ContentLinkChecker>());
        services.TryAddSingleton<IContentDraftCheck, ContentDraftCheck>();
        return services;
    }
}
