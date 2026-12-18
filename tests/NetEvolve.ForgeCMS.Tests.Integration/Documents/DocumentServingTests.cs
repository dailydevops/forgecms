namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.SecurityHeaders;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class DocumentServingTests
{
    private static Task<RoutingHost> StartAsync(
        TestDocumentState? state = null,
        DocumentDefinition[]? documents = null,
        IReadOnlyList<SeedPage>? pages = null,
        CancellationToken ct = default
    ) =>
        DocumentHost.StartAsync(
            pages ?? StandardSite.Pages(),
            state ?? new TestDocumentState(),
            documents ?? [DocumentHost.Xml()],
            ct: ct
        );

    private const string Expected =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\"><url><loc>first</loc></url></urlset>";

    [Test]
    public async Task XmlDocument_IsServed_ByteExact_AndWellFormed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo("application/xml; charset=utf-8");
        _ = await Assert.That(response.Body).IsEqualTo(Expected);
        // No byte order mark: the length is exactly the UTF-8 length of the text.
        _ = await Assert
            .That(response.Header("Content-Length"))
            .IsEqualTo(
                Encoding.UTF8.GetByteCount(Expected).ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
        _ = await Assert.That(XDocument.Parse(response.Body).Root!.Name.LocalName).IsEqualTo("urlset");
    }

    [Test]
    public async Task XmlDocument_EncodesTextAndStaysWellFormed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(new TestDocumentState { Text = "a&b<c>\"d\" \u00e4" }, ct: ct);

        var response = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("<loc>a&amp;b&lt;c&gt;&quot;d&quot; &#xE4;</loc>");
        _ = await Assert
            .That(
                XDocument
                    .Parse(response.Body)
                    .Descendants("{http://www.sitemaps.org/schemas/sitemap/0.9}loc")
                    .Single()
                    .Value
            )
            .IsEqualTo("a&b<c>\"d\" \u00e4");
    }

    [Test]
    public async Task AtomDocument_WithEmptyLinkElement_IsWellFormedXml(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(documents: [DocumentHost.Atom()], ct: ct);

        var response = await host.GetAsync("/feed.xml", cancellationToken: ct);

        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo("application/atom+xml; charset=utf-8");
        _ = await Assert
            .That(response.Body)
            .IsEqualTo(
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><feed xmlns=\"http://www.w3.org/2005/Atom\"><link href=\"https://example.test/feed.xml\" rel=\"self\" /><entry></entry><title>first</title></feed>"
            );
        var feed = XDocument.Parse(response.Body).Root!;
        _ = await Assert
            .That(feed.Elements().Select(e => e.Name.LocalName).ToArray())
            .IsEquivalentTo(["link", "entry", "title"]);
    }

    [Test]
    [Arguments("Xml", "application/xml; charset=utf-8")]
    [Arguments("Atom", "application/atom+xml; charset=utf-8")]
    [Arguments("Rss", "application/rss+xml; charset=utf-8")]
    public async Task EveryXmlContentType_IsSentWithUtf8(string type, string expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            documents: [DocumentHost.Xml("/doc.xml", Enum.Parse<DocumentContentType>(type))],
            ct: ct
        );

        var response = await host.GetAsync("/doc.xml", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo(expected);
    }

    [Test]
    public async Task TextDocument_IsServedAsPlainText(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(documents: [DocumentHost.Text()], ct: ct);

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo("text/plain; charset=utf-8");
        _ = await Assert.That(response.Body).IsEqualTo("User-agent: *\nfirst");
    }

    [Test]
    public async Task Document_HasTheHeadersOfAPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await DocumentHost.StartAsync(
            StandardSite.Pages(),
            new TestDocumentState(),
            [DocumentHost.Xml()],
            endpoints: app => app.UseForgeCmsSecurityHeaders(),
            ct: ct
        );

        var response = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(response.Header("Cache-Control")).StartsWith("public, max-age=");
        _ = await Assert.That(response.Header("ETag")).StartsWith("\"");
        _ = await Assert.That(response.Header("X-Content-Type-Options")).IsEqualTo("nosniff");
        _ = await Assert.That(response.Header("Content-Security-Policy")).IsNotEmpty();
        _ = await Assert.That(response.Header("Referrer-Policy")).IsNotEmpty();
    }

    [Test]
    public async Task Head_SendsHeadersWithoutBody(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var get = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        var head = await host.SendAsync("HEAD", "/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(head.Status).IsEqualTo(200);
        _ = await Assert.That(head.Body).IsEmpty();
        _ = await Assert.That(head.Header("Content-Length")).IsEqualTo(get.Header("Content-Length"));
        _ = await Assert.That(head.Header("ETag")).IsEqualTo(get.Header("ETag"));
        _ = await Assert.That(head.Header("Content-Type")).IsEqualTo(get.Header("Content-Type"));
    }

    [Test]
    public async Task IfNoneMatch_AnswersNotModified(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var first = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        var second = await host.GetAsync(
            "/sitemap.xml",
            headers: h => h["If-None-Match"] = first.Header("ETag"),
            cancellationToken: ct
        );

        _ = await Assert.That(second.Status).IsEqualTo(304);
        _ = await Assert.That(second.Body).IsEmpty();
        _ = await Assert.That(second.Header("ETag")).IsEqualTo(first.Header("ETag"));
    }

    [Test]
    [Arguments("POST")]
    [Arguments("PUT")]
    [Arguments("DELETE")]
    public async Task OtherMethods_Answer405_WithoutRendering(string method, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.SendAsync(method, "/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(405);
        _ = await Assert.That(response.Header("Allow")).IsEqualTo("GET, HEAD");
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(0);
    }

    [Test]
    [Arguments("/Sitemap.xml")]
    [Arguments("/sitemap.xml/")]
    [Arguments("/sitemap.XML")]
    [Arguments("/other/sitemap.xml")]
    [Arguments("/sitemap.xml.txt")]
    [Arguments("/sitemap.xml%2F")]
    public async Task OnlyTheExactAddress_IsServed(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Header("Content-Type")).StartsWith("text/html");
    }

    [Test]
    public async Task Query_IsIgnored_AndNeverCreatesACacheEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var plain = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        var query = await host.GetAsync("/sitemap.xml", "?x=1&y=%3Cscript%3E", cancellationToken: ct);

        _ = await Assert.That(query.Status).IsEqualTo(200);
        _ = await Assert.That(query.Body).IsEqualTo(plain.Body);
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(1);
    }

    [Test]
    public async Task UnregisteredAddresses_CreateNoCacheEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        foreach (var path in new[] { "/other.xml", "/robots.txt", "/a/b.xml", "/sitemap.xml/x" })
        {
            var response = await host.GetAsync(path, cancellationToken: ct);
            _ = await Assert.That(response.Status).IsEqualTo(404);
        }

        // Only 404 pages were rendered, no document.
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(4);
        var cached = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        _ = await Assert.That(cached.Status).IsEqualTo(200);
    }

    [Test]
    public async Task ReplacingTheSlotComponent_ChangesTheDocument(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(documents: [DocumentHost.Xml()], ct: ct);
        await host.DisposeAsync();
        await using var replaced = await DocumentHost.StartAsync(
            StandardSite.Pages(),
            new TestDocumentState(),
            [DocumentHost.Xml()],
            services: s =>
                s.Configure<NetEvolve.ForgeCMS.Templates.ForgeTemplateOptions>(o =>
                    o.Registrations.Add(r => r.Use<TestXmlSlot, ReplacedXmlComponent>())
                ),
            ct: ct
        );

        var response = await replaced.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(response.Body).IsEqualTo("<replaced>first</replaced>");
    }

    [Test]
    public async Task DocumentWithoutAComponent_Answers404(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            StandardSite.Pages(),
            services: s =>
            {
                _ = s.AddSingleton(new TestDocumentState());
                _ = s.AddForgeDocument(DocumentHost.Xml());
            },
            cancellationToken: ct
        );

        var response = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
    }

    [Test]
    public async Task RenderError_Answers500_IsNotCached_AndRecovers(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var state = new TestDocumentState { Fail = true };
        await using var host = await StartAsync(state, ct: ct);

        var failed = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        state.Fail = false;
        var recovered = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(failed.Status).IsEqualTo(500);
        _ = await Assert.That(failed.Header("Cache-Control")).IsEqualTo("no-store");
        _ = await Assert.That(recovered.Status).IsEqualTo(200);
    }
}
