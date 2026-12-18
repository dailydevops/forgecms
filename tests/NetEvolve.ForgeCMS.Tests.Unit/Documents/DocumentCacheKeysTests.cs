namespace NetEvolve.ForgeCMS.Tests.Unit.Documents;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Rendering;

public class DocumentCacheKeysTests
{
    private static DocumentTarget Target(string address) =>
        new(new DocumentDefinition(address, DocumentContentType.Xml, typeof(object), (_, _) => default));

    [Test]
    public async Task Key_DependsOnlyOnTheRegisteredAddressAndTheEnvironment(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var a = PageCacheKeys.KeyOf(Target("/a.xml"), "Production");
        var same = PageCacheKeys.KeyOf(Target("/a.xml"), "Production");
        var other = PageCacheKeys.KeyOf(Target("/b.xml"), "Production");
        var env = PageCacheKeys.KeyOf(Target("/a.xml"), "Development");

        _ = await Assert.That(a).IsNotNull().And.IsEqualTo(same);
        _ = await Assert.That(a).IsNotEqualTo(other).And.IsNotEqualTo(env);
    }

    [Test]
    public async Task Tags_AreEverythingAndTheDocuments(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var site = new SiteConfiguration(
            "Synthetic",
            new Uri("https://example.test/"),
            [
                new CollectionDefinition(
                    "pages",
                    "pages",
                    new UrlPattern("/{path}"),
                    null,
                    "PageLayout",
                    ListingPlaces.Header
                ),
            ]
        );

        var tags = PageCacheKeys.TagsOf(Target("/a.xml"), site);

        _ = await Assert.That(tags).IsEquivalentTo([PageCacheKeys.All, PageCacheKeys.Documents]);
    }

    [Test]
    [Arguments("Xml", "application/xml; charset=utf-8")]
    [Arguments("Atom", "application/atom+xml; charset=utf-8")]
    [Arguments("Rss", "application/rss+xml; charset=utf-8")]
    [Arguments("Text", "text/plain; charset=utf-8")]
    public async Task ContentType_IsAlwaysUtf8(string type, string expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(Enum.Parse<DocumentContentType>(type).Header()).IsEqualTo(expected);
    }

    [Test]
    public async Task UnknownContentType_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(() => ((DocumentContentType)99).Header()).Throws<ArgumentOutOfRangeException>();
    }
}
