namespace NetEvolve.ForgeCMS.Plugins.Seo;

using NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>Decides which image a page gets: its own, else the <c>DefaultImage</c> option; an unusable one is reported and left out.</summary>
internal sealed class SeoImages(SeoOptions options, SeoDiagnostics diagnostics, ISiteConfigurationProvider? site = null)
{
    internal const int MaxLength = 500;

    internal Uri? Resolve(Uri? pageImage, string pageTitle)
    {
        if (pageImage is not null)
        {
            if (IsUsable(pageImage))
            {
                return pageImage;
            }

            diagnostics.PageImageInvalid(pageTitle);
            return null;
        }

        if (options.DefaultImage is not { } text)
        {
            return null;
        }

        var image = Parse(text, site?.Current.BaseUrl);
        if (image is null)
        {
            diagnostics.DefaultImageInvalid(text);
        }

        return image;
    }

    private static bool IsUsable(Uri uri) =>
        uri.IsAbsoluteUri
        && uri.Scheme is "http" or "https"
        && uri.Host.Length > 0
        && uri.UserInfo.Length == 0
        && uri.AbsoluteUri.Length <= MaxLength;

    /// <summary>Same rules as the front matter <c>image</c> of the core: an absolute <c>http(s)</c> address or a site-relative path.</summary>
    internal static Uri? Parse(string text, Uri? baseUrl)
    {
        if (text.Length is 0 or > MaxLength || text.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
        {
            return null;
        }

        if (text[0] == '/')
        {
            if (
                baseUrl is null
                || text.Length == 1
                || text[1] == '/'
                || text.Any(c => c is '\\' or '?' or '#' or '%')
                || text.Split('/').Any(s => s is "." or "..")
            )
            {
                return null;
            }

            var address = baseUrl.GetLeftPart(UriPartial.Authority) + baseUrl.AbsolutePath.TrimEnd('/') + text;
            return Uri.TryCreate(address, UriKind.Absolute, out var resolved) && IsUsable(resolved) ? resolved : null;
        }

        return
            text.Contains('\\', StringComparison.Ordinal)
            || !Uri.TryCreate(text, UriKind.Absolute, out var absolute)
            || !IsUsable(absolute)
            ? null
            : absolute;
    }
}
