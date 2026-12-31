namespace NetEvolve.ForgeCMS.Import.WordPress;

using System.Xml;
using System.Xml.Linq;

/// <summary>
/// Reads a WXR export without DTD processing and without any resolver. A document type declaration, an entity expansion, a
/// document or nesting beyond the limits or malformed XML throws an <see cref="XmlException"/>.
/// </summary>
internal static class WxrReader
{
    internal const int MaxDepth = 32;
    internal const int MaxItems = 20000;
    private const long MaxCharacters = 64 * 1024 * 1024;

    private const string ContentNs = "http://purl.org/rss/1.0/modules/content/";
    private const string DcNs = "http://purl.org/dc/elements/1.1/";

    public static WxrDocument Read(Stream xml)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersFromEntities = 1024,
            MaxCharactersInDocument = MaxCharacters,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            CloseInput = false,
        };
        using var reader = XmlReader.Create(xml, settings);
        var root = ReadTree(reader);
        var channel = root.Elements().FirstOrDefault(e => e.Name.LocalName == "channel");
        if (root.Name.LocalName != "rss" || channel is null)
        {
            throw new XmlException("Not a WXR export.");
        }

        var authors = new Dictionary<string, string>(StringComparer.Ordinal);
        var items = new List<WxrItem>();
        foreach (var element in channel.Elements())
        {
            if (IsWp(element, "author"))
            {
                var login = Wp(element, "author_login");
                var display = Wp(element, "author_display_name");
                if (login is { Length: > 0 } && display is { Length: > 0 })
                {
                    authors[login] = display;
                }
            }
            else if (element.Name.LocalName == "item" && element.Name.NamespaceName.Length == 0)
            {
                if (items.Count >= MaxItems)
                {
                    throw new XmlException("Too many items.");
                }

                items.Add(ToItem(element));
            }
        }

        return new WxrDocument(items, authors);
    }

    // The tree is built by hand so the nesting depth can be limited; XDocument.Load has no such limit.
    private static XElement ReadTree(XmlReader reader)
    {
        XElement? root = null;
        XElement? current = null;
        while (reader.Read())
        {
            if (reader.Depth > MaxDepth)
            {
                throw new XmlException("The document is nested too deeply.");
            }

            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    var element = new XElement(XName.Get(reader.LocalName, reader.NamespaceURI));
                    if (reader.HasAttributes)
                    {
                        while (reader.MoveToNextAttribute())
                        {
                            if (reader.NamespaceURI.Length == 0 || reader.Prefix != "xmlns")
                            {
                                element.SetAttributeValue(
                                    XName.Get(reader.LocalName, reader.NamespaceURI),
                                    reader.Value
                                );
                            }
                        }

                        _ = reader.MoveToElement();
                    }

                    current?.Add(element);
                    root ??= element;
                    if (!reader.IsEmptyElement)
                    {
                        current = element;
                    }

                    break;
                case XmlNodeType.EndElement:
                    current = current?.Parent;
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                    current?.Add(new XText(reader.Value));
                    break;
            }
        }

        return root ?? throw new XmlException("The document is empty.");
    }

    private static WxrItem ToItem(XElement item)
    {
        List<string> categories = [];
        List<string> tags = [];
        foreach (
            var c in item.Elements().Where(e => e.Name.LocalName == "category" && e.Name.NamespaceName.Length == 0)
        )
        {
            var name = c.Value.Trim();
            if (name.Length == 0)
            {
                continue;
            }

            switch ((string?)c.Attribute("domain"))
            {
                case "category":
                    categories.Add(name);
                    break;
                case "post_tag":
                    tags.Add(name);
                    break;
            }
        }

        return new WxrItem(
            Wp(item, "post_type"),
            Wp(item, "status"),
            Wp(item, "post_name"),
            item.Elements().FirstOrDefault(e => e.Name.LocalName == "title" && e.Name.NamespaceName.Length == 0)?.Value,
            item.Element(XName.Get("encoded", ContentNs))?.Value,
            Wp(item, "post_date_gmt"),
            Wp(item, "post_date"),
            item.Elements()
                .FirstOrDefault(e => e.Name.LocalName == "pubDate" && e.Name.NamespaceName.Length == 0)
                ?.Value,
            item.Element(XName.Get("creator", DcNs))?.Value,
            Wp(item, "attachment_url"),
            Wp(item, "post_id"),
            categories,
            tags
        );
    }

    private static bool IsWp(XElement e, string name) =>
        e.Name.LocalName == name
        && e.Name.NamespaceName.StartsWith("http://wordpress.org/export/", StringComparison.Ordinal);

    private static string? Wp(XElement parent, string name) =>
        parent.Elements().FirstOrDefault(e => IsWp(e, name))?.Value;
}
