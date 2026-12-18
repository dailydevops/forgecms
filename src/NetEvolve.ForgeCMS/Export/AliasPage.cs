namespace NetEvolve.ForgeCMS.Export;

using System.Net;
using System.Text;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// The page a static export writes for an alias: a meta refresh, an absolute canonical link and a visible link to the target.
/// No script and no style. The refresh and the visible link stay site-relative; the canonical address is absolute
/// (see <see cref="AbsoluteUrls"/>). The target is an address of this site, validated by the route index; it is percent-encoded
/// per segment and then HTML-encoded, so that no character of it can leave the attribute or the text.
/// </summary>
internal static class AliasPage
{
    internal static byte[] Render(string target, string canonical)
    {
        var absolute = WebUtility.HtmlEncode(canonical);
        var href = WebUtility.HtmlEncode(AddressEncoder.Path(target));
        var text = WebUtility.HtmlEncode(target);
        return Encoding.UTF8.GetBytes(
            $"""
            <!DOCTYPE html>
            <html>
            <head>
            <meta charset="utf-8">
            <title>Redirecting</title>
            <meta http-equiv="refresh" content="0; url={href}">
            <link rel="canonical" href="{absolute}">
            </head>
            <body>
            <p>This page has moved to <a href="{href}">{text}</a>.</p>
            </body>
            </html>

            """
        );
    }
}
