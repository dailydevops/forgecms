namespace NetEvolve.ForgeCMS.Forms;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Markdown.Directives;
using NetEvolve.ForgeCMS.Templates;

internal static class ForgeCmsFormsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeForms(this IServiceCollection services)
    {
        _ = services.AddOptions<FormEndpointOptions>().ValidateOnStart();
        services.TryAddSingleton<IValidateOptions<FormEndpointOptions>, FormValidator>();
        return services;
    }

    /// <summary>What the first <c>AddForm</c> adds: the services of the form, its directive and the directive's component.</summary>
    internal static IServiceCollection AddFormServices(this IServiceCollection services)
    {
        _ = services.AddAntiforgery().AddHttpContextAccessor();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<FormRateLimiter>();
        services.TryAddSingleton<FormToken>();
        services.TryAddScoped<FormSubmissionState>();
        services.TryAddScoped<FormFiller>();
        services.TryAddScoped<FormSubmissionHandler>();
        _ = services.Configure<DirectiveOptions>(o =>
            o.Registrations.TryAdd("form", DirectiveRegistration.Create("form", typeof(FormDirective)))
        );
        _ = services.Configure<ForgeTemplateOptions>(o =>
            o.CoreDefaults.Add(r => r.Use<FormDirective, FormDirectiveMarker>())
        );
        return services;
    }
}
