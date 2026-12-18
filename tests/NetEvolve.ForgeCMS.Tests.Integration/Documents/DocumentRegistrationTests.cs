namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class DocumentRegistrationTests
{
    private static Task<RoutingHost> StartAsync(
        DocumentDefinition document,
        Action<ForgeCmsOptions>? options = null,
        CancellationToken ct = default
    ) => DocumentHost.StartAsync(StandardSite.Pages(), new TestDocumentState(), [document], options, ct: ct);

    [Test]
    [Arguments("/sitemap.xml")]
    [Arguments("/feeds/all.atom.xml")]
    [Arguments("/a_b-c/robots.txt")]
    [Arguments("/v1.2/x.txt")]
    public async Task ValidAddress_Starts(string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(DocumentHost.Xml(address), ct: ct);

        _ = await Assert.That((await host.GetAsync(address, cancellationToken: ct)).Status).IsEqualTo(200);
    }

    [Test]
    [Arguments("sitemap.xml")]
    [Arguments("/")]
    [Arguments("")]
    [Arguments("/Sitemap.xml")]
    [Arguments("/sitemap.xml/")]
    [Arguments("/sitemap")]
    [Arguments("/sitemap.html")]
    [Arguments("/index.html")]
    [Arguments("/sitemap.XML")]
    [Arguments("/a//b.xml")]
    [Arguments("//b.xml")]
    [Arguments("/.xml")]
    [Arguments("/.hidden.txt")]
    [Arguments("/a/../b.xml")]
    [Arguments("/a b.xml")]
    [Arguments("/\u00e4.xml")]
    [Arguments("/a%2Fb.xml")]
    [Arguments("/a?b.xml")]
    [Arguments("/a\\b.xml")]
    [Arguments("/_headers")]
    [Arguments("/web.config")]
    public async Task InvalidAddress_StopsTheStart(string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var exception = await Assert.ThrowsAsync<OptionsValidationException>(async () =>
        {
            await using var host = await StartAsync(DocumentHost.Xml(address), ct: ct);
        });

        _ = await Assert.That(exception!.Message).Contains("invalid");
    }

    [Test]
    [Arguments("/media/sitemap.xml")]
    [Arguments("/_content/sitemap.xml")]
    [Arguments("/admin/sitemap.xml")]
    public async Task AddressOnAReservedPrefix_StopsTheStart(string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var exception = await Assert.ThrowsAsync<OptionsValidationException>(async () =>
        {
            await using var host = await StartAsync(
                DocumentHost.Xml(address),
                o => o.ReservedPrefixes.Add("/admin"),
                ct
            );
        });

        _ = await Assert.That(exception!.Message).Contains("reserved prefix");
    }

    [Test]
    public async Task LaterRegistration_OfTheSameAddress_Replaces(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await DocumentHost.StartAsync(
            StandardSite.Pages(),
            new TestDocumentState(),
            [DocumentHost.Xml("/map.xml"), DocumentHost.Text("/map.txt"), DocumentHost.Atom("/map.xml")],
            ct: ct
        );

        var response = await host.GetAsync("/map.xml", cancellationToken: ct);

        _ = await Assert.That(response.Header("Content-Type")).StartsWith("application/atom+xml");
    }
}
