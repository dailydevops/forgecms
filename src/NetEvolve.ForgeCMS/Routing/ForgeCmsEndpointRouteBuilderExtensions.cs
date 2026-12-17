namespace NetEvolve.ForgeCMS.Routing;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.HotReload;
using NetEvolve.ForgeCMS.Http;

/// <summary>Maps the public ForgeCMS request path.</summary>
public static class ForgeCmsEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Maps the ForgeCMS page endpoint as the fallback route: it only matches when no other endpoint does. It answers
    /// <c>GET</c> and <c>HEAD</c>; every other method gets 405 with <c>Allow: GET, HEAD</c> and is never rendered.
    /// </summary>
    /// <remarks>
    /// A draft is shown only when the registered <c>IPreviewAuthorizer</c> permits the request. The host must call
    /// <c>UseAuthentication()</c> before the request reaches this endpoint; the core never authenticates, challenges or writes cookies.
    /// Without an authorizer every draft stays not found.
    /// </remarks>
    /// <param name="app">The application.</param>
    /// <returns>The endpoint convention builder of the fallback route.</returns>
    public static IEndpointConventionBuilder MapForgeCms(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        HotReloadEndpoints.Map(app);
        return app.MapFallback("{*path}", static context =>
                context
                    .RequestServices.GetRequiredService<ForgeCmsEndpoint>()
                    .HandleAsync(context, context.RequestAborted)
            )
            .WithMetadata(PageEndpointMarker.Instance)
            .WithDisplayName("ForgeCMS");
    }
}
