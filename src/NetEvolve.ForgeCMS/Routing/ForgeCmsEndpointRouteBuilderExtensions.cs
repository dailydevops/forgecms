namespace NetEvolve.ForgeCMS.Routing;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Forms;
using NetEvolve.ForgeCMS.HotReload;
using NetEvolve.ForgeCMS.Http;

/// <summary>Maps the public ForgeCMS request path.</summary>
public static class ForgeCmsEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Maps the ForgeCMS page endpoint as the fallback route: it only matches when no other endpoint does. It answers
    /// <c>GET</c> and <c>HEAD</c>; every other method gets 405 with <c>Allow: GET, HEAD</c> and is never rendered. When a form is
    /// registered with <c>AddForm</c>, its <c>POST</c> endpoint <c>/_forgecms/forms/{name}</c> is mapped as well.
    /// </summary>
    /// <remarks>
    /// A draft is shown only when the registered <c>IPreviewAuthorizer</c> permits the request. The host must call
    /// <c>UseAuthentication()</c> before the request reaches this endpoint; the core never authenticates or challenges. It writes no cookie either, with one exception: a page that embeds a form carries the
    /// antiforgery cookie of ASP.NET Core.
    /// Without an authorizer every draft stays not found.
    /// <para>
    /// Composition with the admin: because this is a fallback route, it also matches the admin prefix when the host's routing runs
    /// before the admin branch. <c>MapForgeCmsAdmin</c> discards that match inside its branch, so it can be called before or after
    /// this method, with or without an explicit <c>UseRouting()</c>; an address below the admin prefix is answered by the admin and
    /// never by this endpoint.
    /// </para>
    /// </remarks>
    /// <param name="app">The application.</param>
    /// <returns>The endpoint convention builder of the fallback route.</returns>
    public static IEndpointConventionBuilder MapForgeCms(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        HotReloadEndpoints.Map(app);
        FormEndpoints.Map(app);
        return app.MapFallback("{*path}", static context =>
                context
                    .RequestServices.GetRequiredService<ForgeCmsEndpoint>()
                    .HandleAsync(context, context.RequestAborted)
            )
            .WithMetadata(PageEndpointMarker.Instance)
            .WithDisplayName("ForgeCMS");
    }
}
