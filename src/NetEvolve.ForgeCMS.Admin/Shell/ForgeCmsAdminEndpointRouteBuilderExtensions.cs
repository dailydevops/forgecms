namespace NetEvolve.ForgeCMS.Admin.Shell;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Admin.Authorization;

/// <summary>Endpoint mapping of the ForgeCMS admin.</summary>
public static class ForgeCmsAdminEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Maps the admin below <paramref name="path"/>. The configured policy applies to every admin route, the sign-out endpoint and the Blazor hub.
    /// </summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <param name="path">The path prefix, for example <c>/admin</c>.</param>
    /// <returns>The convention builder of the admin group.</returns>
    /// <exception cref="OptionsValidationException">No admin policy was configured.</exception>
    public static IEndpointConventionBuilder MapForgeCmsAdmin(this IEndpointRouteBuilder endpoints, string path)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // Reading Value runs the validators: no policy means no mapping.
        var policy = endpoints.ServiceProvider.GetRequiredService<IOptions<ForgeCmsAdminOptions>>().Value.Policy!;
        var prefix = "/" + path.Trim('/');
        if (!string.Equals(prefix, AdminApp.Path, StringComparison.OrdinalIgnoreCase))
        {
            // Blazor matches the page templates literally, so a group prefix breaks the router.
            throw new ArgumentException($"The admin can only be mapped at '{AdminApp.Path}'.", nameof(path));
        }

        var group = endpoints.MapGroup(string.Empty);
        _ = group.MapRazorComponents<AdminApp>().AddInteractiveServerRenderMode();
        _ = group.MapPost(prefix + "/sign-out", (Delegate)SignOutAsync);
        _ = group.RequireAuthorization(policy);
        return group;
    }

    private static async Task<IResult> SignOutAsync(HttpContext context)
    {
        await context.SignOutAsync().ConfigureAwait(false);
        return Results.LocalRedirect("~/");
    }
}
