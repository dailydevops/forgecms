namespace NetEvolve.ForgeCMS.Tests.Unit.Import.WordPress;

using System.IO.Compression;
using System.Text;

/// <summary>Small synthetic WXR exports; every name, text and address is invented.</summary>
internal static class WxrFixtures
{
    private const string Header =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" ?>"
        + "<rss version=\"2.0\" xmlns:excerpt=\"http://wordpress.org/export/1.2/excerpt/\" xmlns:content=\"http://purl.org/rss/1.0/modules/content/\""
        + " xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:wp=\"http://wordpress.org/export/1.2/\"><channel><title>Sample</title>"
        + "<wp:author><wp:author_login>jdoe</wp:author_login><wp:author_email>jdoe@example.invalid</wp:author_email>"
        + "<wp:author_display_name><![CDATA[Jane Doe]]></wp:author_display_name></wp:author>";

    public const string Footer = "</channel></rss>";

    public const string PostHtml =
        "First paragraph with <strong>bold</strong> and a <a href=\"https://example.invalid/a\">link</a>.\n\n"
        + "<h2>Heading</h2>\n<ul><li>One</li><li>Two</li></ul>\n"
        + "<script>alert('x')</script><iframe src=\"https://example.invalid/embed\"></iframe>"
        + "<p><a href=\"javascript:alert(1)\">bad link</a> <img src=\"https://example.invalid/wp-content/uploads/2024/05/photo.png\" alt=\"A photo\"/></p>";

    public static string Item(
        string type,
        string status,
        string name,
        string title,
        string html = "Body text.",
        string? extra = null
    ) =>
        "<item><title>"
        + title
        + "</title><dc:creator><![CDATA[jdoe]]></dc:creator><content:encoded><![CDATA["
        + html
        + "]]></content:encoded><wp:post_id>7</wp:post_id><wp:post_date_gmt>2024-05-01 10:30:00</wp:post_date_gmt>"
        + "<wp:post_name><![CDATA["
        + name
        + "]]></wp:post_name><wp:status>"
        + status
        + "</wp:status><wp:post_type>"
        + type
        + "</wp:post_type>"
        + extra
        + "</item>";

    public const string Taxonomies =
        "<category domain=\"category\" nicename=\"news\"><![CDATA[News]]></category>"
        + "<category domain=\"post_tag\" nicename=\"dotnet\"><![CDATA[dotnet]]></category>";

    public static string Attachment(string url) =>
        "<item><title>photo</title><wp:post_name>photo</wp:post_name><wp:status>inherit</wp:status><wp:post_type>attachment</wp:post_type>"
        + "<wp:attachment_url><![CDATA["
        + url
        + "]]></wp:attachment_url></item>";

    public static string Export(params string[] items) => Header + string.Concat(items) + Footer;

    public static string Full() =>
        Export(
            Item("post", "publish", "Hello-World", "Hello World", PostHtml, Taxonomies),
            Item("page", "publish", "about", "About"),
            Item("post", "draft", "work-in-progress", "Work in progress"),
            Item("nav_menu_item", "publish", "menu", "Menu"),
            Attachment("https://example.invalid/wp-content/uploads/2024/05/photo.png"),
            Attachment("https://example.invalid/wp-content/uploads/2024/05/missing.png")
        );

    public static MemoryStream Bytes(string text) => new(new UTF8Encoding(false).GetBytes(text));

    public static MemoryStream Zip(string xml, params (string Name, byte[] Content)[] files)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var entry = zip.CreateEntry("export.xml").Open())
            {
                entry.Write(Encoding.UTF8.GetBytes(xml));
            }

            foreach (var (name, content) in files)
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(content);
            }
        }

        stream.Position = 0;
        return stream;
    }

    public static string BillionLaughs() =>
        "<?xml version=\"1.0\"?><!DOCTYPE lolz [<!ENTITY lol \"lol\"><!ENTITY lol2 \"&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;\">"
        + "<!ENTITY lol3 \"&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;\">]>"
        + "<rss version=\"2.0\"><channel><item><title>&lol3;</title></item></channel></rss>";

    public static string Xxe() =>
        "<?xml version=\"1.0\"?><!DOCTYPE foo [<!ENTITY xxe SYSTEM \"file:///etc/hostname\">]>"
        + "<rss version=\"2.0\"><channel><item><title>&xxe;</title></item></channel></rss>";
}
