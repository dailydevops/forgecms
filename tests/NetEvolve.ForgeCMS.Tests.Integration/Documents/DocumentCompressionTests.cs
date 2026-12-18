namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Tests.Integration.Http;

public class DocumentCompressionTests
{
    [Test]
    [Arguments("Xml", "/doc.xml", "application/xml")]
    [Arguments("Atom", "/doc.xml", "application/atom+xml")]
    [Arguments("Rss", "/doc.xml", "application/rss+xml")]
    [Arguments("Text", "/doc.txt", "text/plain")]
    public async Task EveryContentType_IsCompressed_WithWeakEtagAndVary(
        string type,
        string address,
        string mime,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var kind = Enum.Parse<DocumentContentType>(type);
        var document = kind == DocumentContentType.Text ? DocumentHost.Text(address) : DocumentHost.Xml(address, kind);
        await using var host = await HttpHost.StartAsync(
            services: s => DocumentHost.Register(s, new TestDocumentState(), document),
            cancellationToken: ct
        );

        var response = await host.GetAsync(address, "gzip", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).StartsWith(mime);
        _ = await Assert.That(response.Header("Content-Encoding")).IsEqualTo("gzip");
        _ = await Assert.That(response.Header("Vary")).Contains("Accept-Encoding");
        _ = await Assert.That(response.Header("ETag")).StartsWith("W/\"");
        _ = await Assert.That(response.Text()).Contains("first");
    }

    [Test]
    public async Task WithoutAcceptEncoding_IsIdentity(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(
            services: s => DocumentHost.Register(s, new TestDocumentState(), DocumentHost.Text("/robots.txt")),
            cancellationToken: ct
        );

        var response = await host.GetAsync("/robots.txt", null, cancellationToken: ct);

        _ = await Assert.That(response.Header("Content-Encoding")).IsEmpty();
        _ = await Assert.That(response.Text()).Contains("User-agent");
    }
}
