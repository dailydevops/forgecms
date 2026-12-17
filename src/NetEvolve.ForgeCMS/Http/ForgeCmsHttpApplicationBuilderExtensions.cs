namespace NetEvolve.ForgeCMS.Http;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

/// <summary>Adds the ForgeCMS response compression to the request pipeline.</summary>
public static class ForgeCmsHttpApplicationBuilderExtensions
{
    /// <summary>
    /// Compresses responses with Brotli or gzip (fixed fast level, no options) for HTML, CSS, JavaScript, XML and SVG, per
    /// request. A compressed response carries <c>Vary: Accept-Encoding</c> and a weak <c>ETag</c>; 304 and <c>HEAD</c> keep working.
    /// Only responses of the ForgeCMS page endpoint and of static asset endpoints are candidates; every other response, including
    /// every dynamic admin or host endpoint at any path, is never compressed (BREACH). Also never compressed: responses that set a cookie,
    /// responses to authenticated requests (including the draft preview), <c>no-store</c> responses, responses that already carry a
    /// <c>Content-Encoding</c>, and any status other than 200. Call it early in the pipeline, after authentication if the host
    /// authenticates there, and before <c>MapForgeCms</c>.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The same <paramref name="app"/>.</returns>
    public static IApplicationBuilder UseForgeCmsCompression(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // The framework only adds Vary when the request offers an encoding. Every response that could be compressed for
        // another request must name the header, or a shared cache could hand the identity copy to a client that wants gzip, and vice versa.
        _ = app.Use(
            static (context, next) =>
            {
                context.Response.OnStarting(
                    static state =>
                    {
                        var current = (HttpContext)state;
                        if (
                            CompressionPolicy.Allows(current)
                            && !current
                                .Response.Headers.Vary.ToString()
                                .Contains(HeaderNames.AcceptEncoding, StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            current.Response.Headers.Append(HeaderNames.Vary, HeaderNames.AcceptEncoding);
                        }

                        return Task.CompletedTask;
                    },
                    context
                );
                return next(context);
            }
        );
        return app.UseResponseCompression();
    }
}
