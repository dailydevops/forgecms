namespace NetEvolve.ForgeCMS.Admin.Assets;

using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Builds the Markdown reference the editor inserts for an asset. Nothing from the asset name or the text reaches the Markdown unescaped.</summary>
internal static class AssetReference
{
    // Only these types are embedded as images; every other asset becomes a link.
    private static readonly HashSet<string> ImageTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/png",
        "image/jpeg",
        "image/gif",
        "image/webp",
        "image/avif",
    };

    private const string Special = "\\[]<>*_`!#|&";

    internal static bool IsImage(string contentType) => ImageTypes.Contains(contentType);

    /// <summary>The site-absolute address (no host); every path segment is encoded.</summary>
    internal static string Address(AssetPath path) =>
        "/" + string.Join('/', path.Value.Split('/').Select(Uri.EscapeDataString));

    /// <summary>
    /// <c>![alt](/media/x.png)</c> for an image, <c>[text](/media/x.pdf)</c> for anything else; the text defaults to the file name.
    /// </summary>
    internal static string Build(AssetInfo asset, string altText)
    {
        ArgumentNullException.ThrowIfNull(asset);
        var text = Escape(altText ?? string.Empty);
        if (IsImage(asset.ContentType))
        {
            return $"![{text}]({Address(asset.Path)})";
        }

        if (text.Length == 0)
        {
            text = Escape(asset.Path.Value[(asset.Path.Value.LastIndexOf('/', StringComparison.Ordinal) + 1)..]);
        }

        return $"[{text}]({Address(asset.Path)})";
    }

    // Line breaks and control characters become a space (one line only); the Markdown specials get a backslash.
    private static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (char.IsControl(c))
            {
                _ = builder.Append(' ');
            }
            else
            {
                if (Special.Contains(c, StringComparison.Ordinal))
                {
                    _ = builder.Append('\\');
                }

                _ = builder.Append(c);
            }
        }

        return builder.ToString().Trim();
    }
}
