namespace NetEvolve.ForgeCMS.Pictures;

using System.Globalization;
using System.Net;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Placements;

/// <summary>
/// Builds the markup of an image for a placement from the variants that exist: a <c>&lt;picture&gt;</c> with one
/// <c>&lt;source&gt;</c> per format (AVIF first, then WebP), or a plain <c>&lt;img&gt;</c> of the original when there is no
/// usable variant or no placement. Every attribute value is HTML-encoded and every path segment is URL-encoded.
/// </summary>
internal static class PictureMarkup
{
    internal const string DefaultSizes = "100vw";

    private static readonly (string Extension, string MediaType)[] Formats =
    [
        (".avif", "image/avif"),
        (".webp", "image/webp"),
    ];

    internal static string Build(
        AssetPath original,
        Placement? placement,
        IReadOnlyList<AssetInfo> variants,
        string alt,
        string sizes,
        bool eager,
        string? cssClass
    )
    {
        ArgumentNullException.ThrowIfNull(variants);
        ArgumentNullException.ThrowIfNull(alt);
        ArgumentNullException.ThrowIfNull(sizes);

        var sources = new List<(string MediaType, List<(int Width, string Url)> Entries)>();
        if (placement is not null)
        {
            foreach (var (extension, mediaType) in Formats)
            {
                var entries = Entries(placement, variants, extension);
                if (entries.Count > 0)
                {
                    sources.Add((mediaType, entries));
                }
            }
        }

        var originalUrl = Url(original);
        var html = new StringBuilder();
        if (sources.Count == 0)
        {
            AppendImage(html, originalUrl, alt, null, null, eager, cssClass);
            return html.ToString();
        }

        _ = html.Append("<picture>");
        foreach (var (mediaType, entries) in sources)
        {
            _ = html.Append("<source type=\"").Append(mediaType).Append("\" srcset=\"");
            _ = html.AppendJoin(
                ", ",
                entries.Select(e =>
                    string.Create(CultureInfo.InvariantCulture, $"{WebUtility.HtmlEncode(e.Url)} {e.Width}w")
                )
            );
            _ = html.Append("\" sizes=\"").Append(WebUtility.HtmlEncode(sizes)).Append("\">");
        }

        // The fallback image is the largest WebP (it has the aspect ratio of the placement); without WebP the original.
        var webp = sources.Find(s => s.MediaType == "image/webp").Entries;
        var largest = sources.SelectMany(s => s.Entries).Max(e => e.Width);
        var height = (int)Math.Round((double)largest * placement!.AspectRatio.Height / placement.AspectRatio.Width);
        AppendImage(html, webp is null ? originalUrl : webp[^1].Url, alt, largest, height, eager, cssClass);
        return html.Append("</picture>").ToString();
    }

    private static List<(int Width, string Url)> Entries(
        Placement placement,
        IReadOnlyList<AssetInfo> variants,
        string extension
    )
    {
        var entries = new List<(int Width, string Url)>();
        foreach (var variant in variants)
        {
            var file = variant.Path.Value[(variant.Path.Value.LastIndexOf('/', StringComparison.Ordinal) + 1)..];
            if (!file.EndsWith(extension, StringComparison.Ordinal))
            {
                continue;
            }

            var name = file[..^extension.Length];
            var hyphen = name.LastIndexOf('-', StringComparison.Ordinal);
            if (
                hyphen > 0
                && name[..hyphen] == placement.Name
                && int.TryParse(name[(hyphen + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var width)
                && width > 0
            )
            {
                entries.Add((width, Url(variant.Path)));
            }
        }

        entries.Sort((a, b) => a.Width.CompareTo(b.Width));
        return entries;
    }

    private static void AppendImage(
        StringBuilder html,
        string url,
        string alt,
        int? width,
        int? height,
        bool eager,
        string? cssClass
    )
    {
        _ = html.Append("<img src=\"")
            .Append(WebUtility.HtmlEncode(url))
            .Append("\" alt=\"")
            .Append(WebUtility.HtmlEncode(alt))
            .Append('"');
        if (width is not null)
        {
            _ = html.Append(CultureInfo.InvariantCulture, $" width=\"{width}\" height=\"{height}\"");
        }

        _ = html.Append(eager ? " loading=\"eager\"" : " loading=\"lazy\"").Append(" decoding=\"async\"");
        if (!string.IsNullOrEmpty(cssClass))
        {
            _ = html.Append(" class=\"").Append(WebUtility.HtmlEncode(cssClass)).Append('"');
        }

        _ = html.Append('>');
    }

    /// <summary>The public address of an asset: assets are served at <c>/&lt;asset path&gt;</c> (see <c>/media</c>).</summary>
    private static string Url(AssetPath path) =>
        "/" + string.Join('/', path.Value.Split('/').Select(Uri.EscapeDataString));
}
