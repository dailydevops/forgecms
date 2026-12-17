namespace NetEvolve.ForgeCMS.Admin.Authorization;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

/// <summary>Registration of the ForgeCMS admin.</summary>
public static class ForgeCmsAdminServiceCollectionExtensions
{
    /// <summary>
    /// Registers the admin (interactive Blazor Server) and its authorization options. The host must also configure authentication,
    /// call <c>UseAuthentication</c>, <c>UseAuthorization</c> and <c>UseAntiforgery</c>, and map the admin with <c>MapForgeCmsAdmin</c>.
    /// Without <see cref="ForgeCmsAdminOptions.RequirePolicy"/> the host fails at startup with an <see cref="OptionsValidationException"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Configures the admin options; must call <see cref="ForgeCmsAdminOptions.RequirePolicy"/>.</param>
    /// <returns>The same <paramref name="services"/> instance.</returns>
    public static IServiceCollection AddForgeCmsAdmin(
        this IServiceCollection services,
        Action<ForgeCmsAdminOptions> configure
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        _ = services.AddRazorComponents().AddInteractiveServerComponents();
        _ = services.AddCascadingAuthenticationState();
        _ = services.AddLocalization();
        _ = services.AddOptions<ForgeCmsAdminOptions>().Configure(configure).ValidateOnStart();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<ForgeCmsAdminOptions>, ForgeCmsAdminOptionsValidator>()
        );
        return services;
    }
}
