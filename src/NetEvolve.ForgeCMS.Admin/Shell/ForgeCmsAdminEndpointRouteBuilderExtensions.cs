namespace NetEvolve.ForgeCMS.Admin.Shell;

using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Admin.Authorization;

/// <summary>Mapping of the ForgeCMS admin.</summary>
public static class ForgeCmsAdminEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Mounts the admin as its own pipeline branch below <paramref name="path"/>. The branch sets up routing, authentication,
    /// authorization and antiforgery itself, so the host only has to register an authentication scheme. The configured policy,
    /// together with the role mapping (<see cref="ForgeCmsAdminOptions.MapRoles"/>: signed in without a role means 403),
    /// applies to every admin route, the sign-out endpoint and the Blazor hub (<c>{path}/_blazor</c>); framework files are served below the prefix too.
    /// </summary>
    /// <remarks>
    /// The call order does not matter: the branch discards an endpoint that the host's routing matched before it (for example the
    /// <c>MapForgeCms()</c> fallback) and matches again. <c>MapForgeCmsAdmin</c> and <c>MapForgeCms()</c> may be called in either order,
    /// with or without an explicit <c>UseRouting()</c>. The prefix is matched per path segment and case-insensitively:
    /// <c>/Admin/x</c> belongs to the admin, <c>/administration</c> does not. Every address below the prefix needs the policy first,
    /// including one that no admin route matches (or matches only for another HTTP method): anonymous callers get 401 and callers without permission 403, so
    /// missing and existing admin addresses look the same to them. Only a permitted caller sees the admin's plain 404, never a ForgeCMS page. The files
    /// listed in the static asset manifest are the only exception and stay public; everything outside the prefix stays with the host.
    /// The host's own middleware that runs before this call (including a host <c>UseAuthorization()</c>) sees the request first and is
    /// not replaced by the branch.
    /// </remarks>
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
        var adminOptions = app.Services.GetRequiredService<IOptions<ForgeCmsAdminOptions>>().Value;
        var policy = adminOptions.Policy!;
        var localization = CreateLocalizationOptions(adminOptions.SupportedCultures);
        var pluginAssemblies = app
            .Services.GetServices<ForgePluginRegistration>()
            .SelectMany(static p => p.AdminAssemblies)
            .Distinct()
            .ToArray();

        // MapStaticAssets throws without a manifest; its documented default location is
        // {ApplicationName}.staticwebassets.endpoints.json in AppContext.BaseDirectory. Passing that exact path keeps check and mapping in step.
        var manifestPath = Path.Combine(
            AppContext.BaseDirectory,
            app.Environment.ApplicationName + ".staticwebassets.endpoints.json"
        );
        var hasManifest = File.Exists(manifestPath);

        _ = app.Map(path, branch =>
        {
            // Response.OnStarting callbacks run last-in-first-out: this one runs before the callbacks of the host's middleware in front of the branch.
            _ = branch.Use(
                static (context, next) =>
                {
                    context.Response.OnStarting(FrameAncestorsFallbackAsync, context);
                    return next(context);
                }
            );
            // The host's own routing may already have run and matched another endpoint (for example the ForgeCMS fallback);
            // UseRouting skips matching when an endpoint is set, so drop it with its route values and match again inside the branch.
            _ = branch.Use(
                static (context, next) =>
                {
                    context.SetEndpoint(null);
                    context.Request.RouteValues.Clear();
                    return next(context);
                }
            );
            // The admin's language: only the Accept-Language header decides, and only inside this branch (host and public site are untouched).
            _ = branch.UseRequestLocalization(localization);
            _ = branch.UseRouting();
            _ = branch.UseAuthentication();
            _ = branch.UseAuthorization();
            // Endpoints with the policy were handled above. Everything else (no match, a 405 endpoint) has to pass the same policy
            // before the outcome of route matching shows; only the manifest's static assets are public.
            _ = branch.Use((HttpContext context, RequestDelegate next) => EnforcePolicyAsync(context, next, policy));
            _ = branch.UseAntiforgery();
            // A page marked hidden does not exist for a caller without its right: the same plain 404 as for an address no route matches.
            _ = branch.Use(static (context, next) => HideForbiddenPageAsync(context, next));
            _ = branch.UseEndpoints(endpoints =>
            {
                if (hasManifest)
                {
                    // Public on purpose: the shell needs _framework/blazor.web.js before any sign-in.
                    endpoints
                        .MapStaticAssets(manifestPath)
                        .Add(static b => b.Metadata.Add(PublicAssetMarker.Instance));
                }

                _ = endpoints
                    .MapRazorComponents<AdminApp>()
                    // Plugin pages (below /plugins/{name}, checked at registration) are endpoints of the same builder: the policy below applies to them too.
                    .AddAdditionalAssemblies(pluginAssemblies)
                    // Blazor would add its own 'frame-ancestors 'self'' header; the full ForgeCMS policy (or the fallback above) applies instead.
                    .AddInteractiveServerRenderMode(static o => o.ContentSecurityFrameAncestorsPolicy = null)
                    .RequireAuthorization(policy);
                _ = endpoints.MapPost("/sign-out", (Delegate)SignOutAsync).RequireAuthorization(policy);
            });
        });
        return app;
    }

    private static RequestLocalizationOptions CreateLocalizationOptions(IEnumerable<string> supportedCultures)
    {
        // "en" is the language of the neutral resources and the fallback; it is always offered.
        var cultures = supportedCultures
            .Append("en")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(static c => CultureInfo.GetCultureInfo(c))
            .ToList();
        return new RequestLocalizationOptions
        {
            DefaultRequestCulture = new RequestCulture("en"),
            SupportedCultures = cultures,
            SupportedUICultures = cultures,
            // ponytail: Accept-Language only; the cookie and query string providers of the default list are dropped on purpose.
            RequestCultureProviders = [new AcceptLanguageHeaderRequestCultureProvider()],
        };
    }

    /// <summary>Marks the endpoints of the static asset manifest as public.</summary>
    private sealed class PublicAssetMarker
    {
        internal static readonly PublicAssetMarker Instance = new();
    }

    /// <summary>
    /// Without the ForgeCMS security-headers middleware and without a host header, the admin forbids framing itself. With the middleware
    /// (it marks every request before the admin runs) the admin sets nothing: this callback runs before the middleware's, so a header set
    /// here would stop the middleware from sending the full policy.
    /// </summary>
    private static Task FrameAncestorsFallbackAsync(object state)
    {
        var context = (HttpContext)state;
        if (
            !context.Items.ContainsKey(ForgeCmsHttpContextItems.SecurityHeadersApplied)
            && !context.Response.Headers.ContainsKey(HeaderNames.ContentSecurityPolicy)
        )
        {
            context.Response.Headers[HeaderNames.ContentSecurityPolicy] = "frame-ancestors 'none'";
        }

        return Task.CompletedTask;
    }

    private static async Task EnforcePolicyAsync(HttpContext context, RequestDelegate next, AuthorizationPolicy policy)
    {
        var endpoint = context.GetEndpoint();
        if (
            endpoint?.Metadata.GetMetadata<IAuthorizeData>() is not null
            || endpoint?.Metadata.GetMetadata<PublicAssetMarker>() is not null
        )
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var services = context.RequestServices;
        var evaluator = services.GetRequiredService<IPolicyEvaluator>();
        var authentication = await evaluator.AuthenticateAsync(policy, context).ConfigureAwait(false);
        var authorization = await evaluator.AuthorizeAsync(policy, authentication, context, null).ConfigureAwait(false);
        await services
            .GetRequiredService<IAuthorizationMiddlewareResultHandler>()
            .HandleAsync(next, context, policy, authorization)
            .ConfigureAwait(false);
    }

    private static async Task HideForbiddenPageAsync(HttpContext context, RequestDelegate next)
    {
        var hidden = context.GetEndpoint()?.Metadata.GetMetadata<HiddenAdminPageAttribute>();
        if (hidden is not null && !await MayOpenAsync(context, hidden.Right).ConfigureAwait(false))
        {
            // Not matched means: nothing handles the request, the branch ends with its plain 404 (nothing is written here).
            context.SetEndpoint(null);
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await next(context).ConfigureAwait(false);
    }

    // Fails closed: any problem (no state, no actor, a throwing authorizer) counts as "may not".
    private static async Task<bool> MayOpenAsync(HttpContext context, CmsRight right)
    {
        try
        {
            var services = context.RequestServices;
            // Outside the renderer the scoped state of the request is not filled yet; it is the same user the renderer would set.
            if (
                services.GetRequiredService<AuthenticationStateProvider>()
                is IHostEnvironmentAuthenticationStateProvider host
            )
            {
                host.SetAuthenticationState(Task.FromResult(new AuthenticationState(context.User)));
            }

            return await HiddenAdminPageAttribute
                .AllowedAsync(
                    services.GetRequiredService<ICurrentActorService>(),
                    services.GetRequiredService<ICmsAuthorizer>(),
                    right,
                    context.RequestAborted
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            return false;
        }
    }

    private static async Task<IResult> SignOutAsync(HttpContext context)
    {
        await context.SignOutAsync().ConfigureAwait(false);
        return Results.LocalRedirect("/");
    }
}
