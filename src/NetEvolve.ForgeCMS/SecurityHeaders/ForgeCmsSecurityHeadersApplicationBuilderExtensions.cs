namespace NetEvolve.ForgeCMS.SecurityHeaders;

using Microsoft.AspNetCore.Builder;

/// <summary>Adds the ForgeCMS security headers to the request pipeline.</summary>
public static class ForgeCmsSecurityHeadersApplicationBuilderExtensions
{
    /// <summary>
    /// Sends the security headers (<c>Content-Security-Policy</c>, <c>X-Content-Type-Options</c>, <c>Referrer-Policy</c> and,
    /// on HTTPS requests outside <c>Development</c>, <c>Strict-Transport-Security</c>) on every response of the host.
    /// Call it at the start of the pipeline. A header another component already set is kept and a warning is logged.
    /// Configure the policy with <see cref="SecurityHeaderOptions"/>.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The same <paramref name="app"/>.</returns>
    public static IApplicationBuilder UseForgeCmsSecurityHeaders(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.UseMiddleware<SecurityHeadersMiddleware>();
    }
}
