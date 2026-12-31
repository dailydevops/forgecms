namespace NetEvolve.ForgeCMS.Admin.Authorization;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Admin.Assets;
using NetEvolve.ForgeCMS.Admin.Audit;
using NetEvolve.ForgeCMS.Admin.Crop;
using NetEvolve.ForgeCMS.Admin.Diagnostics;
using NetEvolve.ForgeCMS.Admin.Import;
using NetEvolve.ForgeCMS.Admin.Migration;
using NetEvolve.ForgeCMS.Admin.Roles;
using NetEvolve.ForgeCMS.Admin.Translation;
using NetEvolve.ForgeCMS.Admin.Workflow;

/// <summary>Registration of the ForgeCMS admin.</summary>
public static class ForgeCmsAdminServiceCollectionExtensions
{
    /// <summary>
    /// Registers the admin (interactive Blazor Server) and its authorization options. The host must also register an authentication scheme
    /// and map the admin with <c>MapForgeCmsAdmin</c>; that call sets up routing, authentication, authorization and antiforgery for the admin branch itself.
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
        services.TryAddSingleton<PluginDiagnosticTexts>();
        _ = services.AddOptions<ForgeCmsAdminOptions>().Configure(configure).ValidateOnStart();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<ForgeCmsAdminOptions>, ForgeCmsAdminOptionsValidator>()
        );
        services.TryAddSingleton<IPreviewAuthorizer, AdminPreviewAuthorizer>();
        // The role mapping decides the rights. Scoped: it reads the authentication state of the current circuit or request. A host registers its own first.
        services.TryAddScoped<ICmsAuthorizer, AdminAuthorizer>();
        services.TryAddScoped<ICurrentActorService, AdminActorService>();
        _ = services.AddForgeAdminSession();
        _ = services
            .AddForgeAdminRoles()
            .AddForgeAdminAssets()
            .AddForgeAdminCrop()
            .AddForgeAdminWorkflow()
            .AddForgeAdminAudit()
            .AddForgeAdminMigration()
            .AddForgeAdminImport()
            .AddForgeAdminTranslation();
        return services;
    }
}
