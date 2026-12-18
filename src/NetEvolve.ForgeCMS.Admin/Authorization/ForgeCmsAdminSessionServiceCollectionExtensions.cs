namespace NetEvolve.ForgeCMS.Admin.Authorization;

using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

internal static class ForgeCmsAdminSessionServiceCollectionExtensions
{
    /// <summary>The revoke flag, the circuit handler and a clock (only when the host registered none). The host's validator is not registered here.</summary>
    internal static IServiceCollection AddForgeAdminSession(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<AdminSessionState>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<CircuitHandler, AdminSessionRevalidator>());
        return services;
    }
}
