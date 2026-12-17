namespace NetEvolve.ForgeCMS.Tests.Integration.Http;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticAssets;
using NetEvolve.ForgeCMS.Http;

public class CompressionTests
{
    private const string Secret = "<form><input name=\"__RequestVerificationToken\" value=\"synthetic-token\"></form>";

    private static void MapStandIns(WebApplication app)
    {
        // Stand-ins for dynamic host and admin endpoints, at the default and at a custom admin prefix.
        _ = app.MapGet("/admin/edit", () => Results.Content(Secret, "text/html"));
        _ = app.MapGet("/backoffice/edit", () => Results.Content(Secret, "text/html"));
        _ = app.MapGet("/api/page", () => Results.Content(Secret, "text/html"));
        _ = app.MapGet("/assets/site.css", () => Results.Content(new string('a', 2000), "text/css"))
            .WithMetadata(new StaticAssetDescriptor { Route = "assets/site.css", AssetPath = "site.css" });
        _ = app.MapGet("/assets/site.png", () => Results.Content(new string('a', 2000), "image/png"))
            .WithMetadata(new StaticAssetDescriptor { Route = "assets/site.png", AssetPath = "site.png" });
        _ = app.MapGet("/cookie", (HttpContext c) =>
            {
                c.Response.Headers.SetCookie = "a=b";
                return Results.Content(new string('a', 2000), "text/css");
            })
            .WithMetadata(new StaticAssetDescriptor { Route = "cookie", AssetPath = "cookie" });
    }

    [Test]
    [Arguments("gzip", "gzip")]
    [Arguments("br", "br")]
    [Arguments("gzip, br", "br")]
    public async Task Page_Compressed_WithWeakEtagAndVary(string accept, string expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(cancellationToken: ct);

        var response = await host.GetAsync("/about", accept, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Encoding")).IsEqualTo(expected);
        _ = await Assert.That(response.Header("Vary")).IsEqualTo("Accept-Encoding");
        _ = await Assert.That(response.Header("ETag")).StartsWith("W/\"");
        _ = await Assert.That(response.Text()).Contains("<h1>About us</h1>");
    }

    [Test]
    public async Task Page_WithoutAcceptEncoding_IsIdentityWithStrongEtagAndVary(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(cancellationToken: ct);

        var response = await host.GetAsync("/about", null, cancellationToken: ct);

        _ = await Assert.That(response.Header("Content-Encoding")).IsEmpty();
        _ = await Assert.That(response.Header("Vary")).Contains("Accept-Encoding");
        _ = await Assert.That(response.Header("ETag")).StartsWith("\"");
        _ = await Assert.That(response.Text()).Contains("<h1>About us</h1>");
    }

    [Test]
    [Arguments("br;q=abc")]
    [Arguments("unknown")]
    [Arguments("identity")]
    [Arguments("gzip;q=0, br;q=0")]
    [Arguments(",,;;==")]
    [Arguments("gz\u0001ip")]
    public async Task Page_UnsupportedOrMalformedAcceptEncoding_IsIdentity(string accept, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(cancellationToken: ct);

        var response = await host.GetAsync("/about", accept, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Encoding")).IsEmpty();
        _ = await Assert.That(response.Text()).Contains("<h1>About us</h1>");
    }

    [Test]
    public async Task Page_IfNoneMatch_WeakAndOriginalStrongValueGive304(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(cancellationToken: ct);
        var strong = (await host.GetAsync("/about", null, cancellationToken: ct)).Header("ETag");
        var weak = (await host.GetAsync("/about", "gzip", cancellationToken: ct)).Header("ETag");

        foreach (var candidate in new[] { weak, strong })
        {
            var response = await host.GetAsync("/about", "gzip", h => h.IfNoneMatch = candidate, ct);

            _ = await Assert.That(response.Status).IsEqualTo(304);
            _ = await Assert.That(response.Body.Length).IsEqualTo(0);
            _ = await Assert.That(response.Header("Content-Encoding")).IsEmpty();
        }

        _ = await Assert.That(weak).IsEqualTo("W/" + strong);
    }

    [Test]
    public async Task Page_IfNoneMatch_OfAnotherEntityGives200(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(cancellationToken: ct);

        var response = await host.GetAsync("/about", "gzip", h => h.IfNoneMatch = "W/\"other\"", ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
    }

    [Test]
    public async Task Page_Head_HasHeadersOfGetAndNoBody(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(cancellationToken: ct);
        var get = await host.GetAsync("/about", "gzip", cancellationToken: ct);

        var head = await host.SendAsync("HEAD", "/about", h => h.AcceptEncoding = "gzip", ct);

        _ = await Assert.That(head.Status).IsEqualTo(200);
        _ = await Assert.That(head.Body.Length).IsEqualTo(0);
        _ = await Assert.That(head.Header("Vary")).Contains("Accept-Encoding");
        _ = await Assert.That(head.Header("ETag")).IsEqualTo(get.Header("ETag"));
    }

    [Test]
    public async Task NotFound_IsNotCompressed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(cancellationToken: ct);

        var response = await host.GetAsync("/nothing-here", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Header("Content-Encoding")).IsEmpty();
    }

    [Test]
    [Arguments("/admin/edit")]
    [Arguments("/backoffice/edit")]
    [Arguments("/api/page")]
    public async Task DynamicHostAndAdminEndpoints_AreNeverCompressed(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(MapStandIns, cancellationToken: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Encoding")).IsEmpty();
        _ = await Assert.That(response.Text()).IsEqualTo(Secret);
    }

    [Test]
    public async Task StaticAssetEndpoint_Compressible_IsCompressed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(MapStandIns, cancellationToken: ct);

        var response = await host.GetAsync("/assets/site.css", cancellationToken: ct);

        _ = await Assert.That(response.Header("Content-Encoding")).IsEqualTo("br");
        _ = await Assert.That(response.Text()).IsEqualTo(new string('a', 2000));
    }

    [Test]
    public async Task StaticAssetEndpoint_Image_IsNotCompressed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(MapStandIns, cancellationToken: ct);

        var response = await host.GetAsync("/assets/site.png", cancellationToken: ct);

        _ = await Assert.That(response.Header("Content-Encoding")).IsEmpty();
    }

    [Test]
    public async Task Response_WithSetCookie_IsNotCompressed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(MapStandIns, cancellationToken: ct);

        var response = await host.GetAsync("/cookie", cancellationToken: ct);

        _ = await Assert.That(response.Header("Content-Encoding")).IsEmpty();
    }

    [Test]
    public async Task Page_ForAuthenticatedUser_IsNotCompressed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(cancellationToken: ct);

        var response = await host.GetAsync("/about", headers: h => h["X-Test-User"] = "1", cancellationToken: ct);

        _ = await Assert.That(response.Header("Content-Encoding")).IsEmpty();
        _ = await Assert.That(response.Header("ETag")).StartsWith("\"");
    }

    [Test]
    public async Task Page_WithAuthorizationHeader_IsNotCompressed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HttpHost.StartAsync(cancellationToken: ct);

        var response = await host.GetAsync(
            "/about",
            headers: h => h.Authorization = "Bearer synthetic",
            cancellationToken: ct
        );

        _ = await Assert.That(response.Header("Content-Encoding")).IsEmpty();
    }

    [Test]
    public async Task Policy_NoStoreStatusAndExistingEncoding_AreNotCompressed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var marked = new Endpoint(null, new EndpointMetadataCollection(PageEndpointMarker.Instance), "page");

        _ = await Assert.That(Allows(marked, null, 200)).IsTrue();
        _ = await Assert.That(Allows(marked, h => h.CacheControl = "private, No-Store", 200)).IsFalse();
        _ = await Assert.That(Allows(marked, h => h.ContentEncoding = "br", 200)).IsFalse();
        _ = await Assert.That(Allows(marked, null, 404)).IsFalse();
        _ = await Assert.That(Allows(marked, null, 206)).IsFalse();
        _ = await Assert.That(Allows(null, null, 200)).IsFalse();
        _ = await Assert.That(Allows(new Endpoint(null, new EndpointMetadataCollection(), "x"), null, 200)).IsFalse();
    }

    private static bool Allows(Endpoint? endpoint, Action<IHeaderDictionary>? headers, int status)
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(endpoint);
        context.Response.StatusCode = status;
        context.Response.ContentType = "text/html";
        headers?.Invoke(context.Response.Headers);
        return CompressionPolicy.Allows(context);
    }
}
