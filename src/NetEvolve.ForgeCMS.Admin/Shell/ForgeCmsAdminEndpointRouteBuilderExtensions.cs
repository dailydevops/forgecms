namespace NetEvolve.ForgeCMS.Admin.Shell;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Admin.Authorization;

/// <summary>Mapping of the ForgeCMS admin.</summary>
public static class ForgeCmsAdminEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Mounts the admin as its own pipeline branch below <paramref name="path"/>. The branch sets up routing, authentication,
    /// authorization and antiforgery itself, so the host only has to register an authentication scheme. The configured policy
    /// applies to every admin route, the sign-out endpoint and the Blazor hub (<c>{path}/_blazor</c>); framework files are served below the prefix too.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <param name="path">The path prefix: starts with <c>/</c>, is not <c>/</c>, does not end with <c>/</c> and contains no whitespace.</param>
    /// <returns>The same <paramref name="app"/> instance.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is not a valid prefix.</exception>
    /// <exception cref="OptionsValidationException">No admin policy was configured.</exception>
    public static WebApplication MapForgeCmsAdmin(this WebApplication app, string path = "/admin")
    {
        ArgumentNullException.ThrowIfNull(app);
        if (
            string.IsNullOrEmpty(path)
            || path.Length < 2
            || path[0] != '/'
            || path[^1] == '/'
            || path.Any(char.IsWhiteSpace)
        )
        {
            throw new ArgumentException(
                "The admin path must start with '/', must not be '/', must not end with '/' and must not contain whitespace.",
                nameof(path)
            );
        }

        // Reading Value runs the validators: no policy means no mapping.
        var policy = app.Services.GetRequiredService<IOptions<ForgeCmsAdminOptions>>().Value.Policy!;

        // MapStaticAssets throws without a manifest; its documented default location is
        // {ApplicationName}.staticwebassets.endpoints.json in AppContext.BaseDirectory. Passing that exact path keeps check and mapping in step.
        var manifestPath = Path.Combine(
            AppContext.BaseDirectory,
            app.Environment.ApplicationName + ".staticwebassets.endpoints.json"
        );
        var hasManifest = File.Exists(manifestPath);

        _ = app.Map(path, branch =>
        {
            _ = branch.UseRouting();
            _ = branch.UseAuthentication();
            _ = branch.UseAuthorization();
            _ = branch.UseAntiforgery();
            _ = branch.UseEndpoints(endpoints =>
            {
                if (hasManifest)
                {
                    // Public on purpose: the shell needs _framework/blazor.web.js before any sign-in.
                    _ = endpoints.MapStaticAssets(manifestPath);
                }

                _ = endpoints
                    .MapRazorComponents<AdminApp>()
                    .AddInteractiveServerRenderMode()
                    .RequireAuthorization(policy);
                _ = endpoints.MapPost("/sign-out", (Delegate)SignOutAsync).RequireAuthorization(policy);
            });
        });
        return app;
    }

    private static async Task<IResult> SignOutAsync(HttpContext context)
    {
        await context.SignOutAsync().ConfigureAwait(false);
        return Results.LocalRedirect("/");
    }
}
