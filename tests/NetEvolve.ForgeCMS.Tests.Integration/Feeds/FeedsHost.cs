namespace NetEvolve.ForgeCMS.Tests.Integration.Feeds;

using System.ServiceModel.Syndication;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>Starts the standard test site and reads the feeds and the sitemap the way a client would: DTDs prohibited, nothing fetched.</summary>
internal static class FeedsHost
{
    internal const string Base = "https://example.test";
    internal const string SitemapNamespace = "http://www.sitemaps.org/schemas/sitemap/0.9";

    // The sitemap protocol (https://www.sitemaps.org/protocol.html) written by hand; it is never downloaded.
    private const string SitemapSchema = """
        <xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"
                    xmlns="http://www.sitemaps.org/schemas/sitemap/0.9"
                    targetNamespace="http://www.sitemaps.org/schemas/sitemap/0.9"
                    elementFormDefault="qualified">
          <xsd:element name="urlset">
            <xsd:complexType>
              <xsd:sequence>
                <xsd:element name="url" type="tUrl" maxOccurs="50000"/>
              </xsd:sequence>
            </xsd:complexType>
          </xsd:element>
          <xsd:complexType name="tUrl">
            <xsd:sequence>
              <xsd:element name="loc" type="tLoc"/>
              <xsd:element name="lastmod" type="tLastmod" minOccurs="0"/>
              <xsd:element name="changefreq" type="tChangeFreq" minOccurs="0"/>
              <xsd:element name="priority" type="tPriority" minOccurs="0"/>
            </xsd:sequence>
          </xsd:complexType>
          <xsd:simpleType name="tLoc">
            <xsd:restriction base="xsd:anyURI">
              <xsd:minLength value="12"/>
              <xsd:maxLength value="2048"/>
              <xsd:pattern value="https?://.+"/>
            </xsd:restriction>
          </xsd:simpleType>
          <xsd:simpleType name="tLastmod">
            <xsd:union memberTypes="xsd:date xsd:dateTime"/>
          </xsd:simpleType>
          <xsd:simpleType name="tChangeFreq">
            <xsd:restriction base="xsd:string">
              <xsd:enumeration value="always"/>
              <xsd:enumeration value="hourly"/>
              <xsd:enumeration value="daily"/>
              <xsd:enumeration value="weekly"/>
              <xsd:enumeration value="monthly"/>
              <xsd:enumeration value="yearly"/>
              <xsd:enumeration value="never"/>
            </xsd:restriction>
          </xsd:simpleType>
          <xsd:simpleType name="tPriority">
            <xsd:restriction base="xsd:decimal">
              <xsd:minInclusive value="0.0"/>
              <xsd:maxInclusive value="1.0"/>
            </xsd:restriction>
          </xsd:simpleType>
        </xsd:schema>
        """;

    internal static Task<RoutingHost> StartAsync(
        IReadOnlyList<SeedPage>? pages = null,
        Action<ForgeCmsOptions>? options = null,
        Action<IServiceCollection>? services = null,
        CancellationToken ct = default
    ) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(),
            pages ?? StandardSite.Pages(),
            options,
            services,
            cancellationToken: ct
        );

    internal static XmlReaderSettings Settings() =>
        new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    internal static SyndicationFeed ReadFeed(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), Settings());
        return SyndicationFeed.Load(reader);
    }

    /// <summary>Validates the sitemap against the hand-written schema and returns the errors.</summary>
    internal static List<string> ValidateSitemap(string xml)
    {
        var schemas = new XmlSchemaSet { XmlResolver = null };
        using (var schemaReader = XmlReader.Create(new StringReader(SitemapSchema), Settings()))
        {
            _ = schemas.Add(SitemapNamespace, schemaReader);
        }

        var errors = new List<string>();
        var settings = Settings();
        settings.ValidationType = ValidationType.Schema;
        settings.Schemas = schemas;
        settings.ValidationEventHandler += (_, e) => errors.Add(e.Message);
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        while (reader.Read()) { }

        return errors;
    }

    internal static List<XElement> Urls(string xml) =>
        [.. XDocument.Parse(xml).Root!.Elements(XName.Get("url", SitemapNamespace))];

    internal static string Loc(XElement url) => url.Element(XName.Get("loc", SitemapNamespace))!.Value;

    internal static string? LastMod(XElement url) => url.Element(XName.Get("lastmod", SitemapNamespace))?.Value;

    internal static IEnumerable<string> Locs(string xml) => Urls(xml).Select(Loc);

    internal static Action<IServiceCollection> Replace<TSlot, TComponent>()
        where TSlot : Microsoft.AspNetCore.Components.ComponentBase
        where TComponent : TSlot =>
        s => s.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(r => r.Use<TSlot, TComponent>()));
}
