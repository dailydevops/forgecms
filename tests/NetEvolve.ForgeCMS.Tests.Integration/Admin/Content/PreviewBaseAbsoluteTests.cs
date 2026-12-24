namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Content;

using System.Net;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class PreviewBaseAbsoluteTests
{
    private static async Task<string> FirstHtmlAsync(string content, string route, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(content);
        fixture.Write("pages/gallery/index.md", "---\ntitle: Gallery\n---\n![x](photo.png)");
        fixture.Write("de/pages/gallery/index.md", "---\ntitle: Galerie\n---\n![x](photo.png)");
        await using var app = await PreviewBaseAddressTests.StartAsync(fixture.Root, ct);
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);
        using var response = await client.GetAsync(new Uri("/cms" + route, UriKind.Relative), ct);
        return await response.Content.ReadAsStringAsync(ct);
    }

    [Test]
    public async Task Edit_FirstResponse_CarriesTheAbsoluteBase(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var html = await FirstHtmlAsync(
            PreviewBaseAddressTests.SingleLanguage,
            "/content/pages/edit/pages/gallery/index.md",
            ct
        );

        _ = await Assert.That(WebUtility.HtmlDecode(html)).Contains("<base href=\"http://localhost/gallery/\">");
    }

    [Test]
    public async Task Edit_GermanAddress_FirstResponseCarriesTheAbsoluteBase(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var html = await FirstHtmlAsync(
            PreviewBaseAddressTests.TwoLanguages,
            "/content/pages/edit/de/pages/gallery/index.md",
            ct
        );

        _ = await Assert.That(WebUtility.HtmlDecode(html)).Contains("<base href=\"http://localhost/de/");
    }
}
