namespace NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki;

using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

/// <summary>
/// Turns the inline <c>style</c> attributes of an SVG into presentation attributes. The default Content-Security-Policy
/// (<c>style-src 'self'</c>) drops the former, and diagrams such as PlantUML draw their lines only there. Declarations that
/// are no presentation attribute are removed with the attribute; a browser would have blocked them anyway. The background of
/// the root element becomes a rectangle.
/// </summary>
internal static partial class SvgPresentationAttributes
{
    private static readonly HashSet<string> Names = new(StringComparer.Ordinal)
    {
        "color",
        "display",
        "dominant-baseline",
        "fill",
        "fill-opacity",
        "fill-rule",
        "font-family",
        "font-size",
        "font-style",
        "font-variant",
        "font-weight",
        "letter-spacing",
        "marker-end",
        "marker-mid",
        "marker-start",
        "opacity",
        "paint-order",
        "shape-rendering",
        "stop-color",
        "stop-opacity",
        "stroke",
        "stroke-dasharray",
        "stroke-dashoffset",
        "stroke-linecap",
        "stroke-linejoin",
        "stroke-miterlimit",
        "stroke-opacity",
        "stroke-width",
        "text-anchor",
        "text-decoration",
        "visibility",
        "word-spacing",
    };

    // An SVG without style attributes, or one that is not well-formed XML, is returned unchanged.
    internal static string Apply(string svg)
    {
        if (!svg.Contains("style=", StringComparison.Ordinal))
        {
            return svg;
        }

        XElement root;
        try
        {
            root = XElement.Parse(svg, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException)
        {
            return svg;
        }

        var background = BackgroundOf(root);

        foreach (var element in root.DescendantsAndSelf())
        {
            if (element.Attribute("style") is not { } style)
            {
                continue;
            }

            foreach (var declaration in style.Value.Split(';'))
            {
                var colon = declaration.IndexOf(':', StringComparison.Ordinal);
                if (colon < 0)
                {
                    continue;
                }

                var name = declaration[..colon].Trim();
                var value = declaration[(colon + 1)..].Replace("!important", "", StringComparison.Ordinal).Trim();
                // A style wins over an attribute of the same name; only references inside the SVG are kept.
                if (value.Length > 0 && Names.Contains(name) && !ExternalReference().IsMatch(value))
                {
                    element.SetAttributeValue(name, value);
                }
            }

            style.Remove();
        }

        // Without its background a diagram with dark lines cannot be read on a dark page.
        if (background is not null)
        {
            root.AddFirst(
                new XElement(
                    root.Name.Namespace + "rect",
                    new XAttribute("width", "100%"),
                    new XAttribute("height", "100%"),
                    new XAttribute("fill", background)
                )
            );
        }

        return root.ToString(SaveOptions.DisableFormatting);
    }

    // The colour of "background:#FFFFFF" in the style of the root element; anything but a plain colour is ignored.
    private static string? BackgroundOf(XElement root)
    {
        var match = Background().Match(root.Attribute("style")?.Value ?? "");
        return match.Success ? match.Groups[1].Value : null;
    }

    [GeneratedRegex(
        @"(?:^|;)\s*background(?:-color)?\s*:\s*(#[0-9a-f]{3,8}|[a-z]+)\s*(?:;|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex Background();

    // url( followed by anything but a fragment, and CSS escapes that could hide one.
    [GeneratedRegex(@"url\((?!\s*[""']?#)|\\", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExternalReference();
}
