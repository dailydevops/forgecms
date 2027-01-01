namespace NetEvolve.ForgeCMS.Tests.Unit.Routing;

using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Tests.Unit.Site;

public class ForgeCmsEndpointTests
{
    private sealed class HeaderAuthorizer : IPreviewAuthorizer
    {
        public ValueTask<bool> MayPreviewAsync(HttpContext context, CancellationToken ct) =>
            ValueTask.FromResult(context.Request.Headers.ContainsKey("X-Editor"));

        public ValueTask<bool> MayPreviewAsync(HttpContext context, ContentItem item, CancellationToken ct) =>
            MayPreviewAsync(context, ct);
    }

    private static Task<SiteHost> StartAsync(CancellationToken ct) =>
        SiteHost.StartAsync(
            configure: b => b.Services.AddSingleton<IPreviewAuthorizer>(new HeaderAuthorizer()),
            ct: ct
        );

    [Test]
    [Arguments("POST")]
    [Arguments("DELETE")]
    public async Task OtherMethods_Are405(string method, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.SendAsync(method, "/about", ct: ct);

        _ = await Assert.That(response.Status).IsEqualTo(405);
        _ = await Assert.That(response.Headers.Allow.ToString()).IsEqualTo("GET, HEAD");
        _ = await Assert.That(response.Headers.CacheControl.ToString()).IsEqualTo("no-store");
    }

    [Test]
    public async Task Page_IsCacheableWithAValidatorThatAnswers304(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var get = await host.GetAsync("/about", ct);
        var head = await host.SendAsync("HEAD", "/about", ct: ct);
        var etag = get.Headers.ETag.ToString();
        var same = await host.SendAsync("GET", "/about", r => r.Headers.IfNoneMatch = etag, ct);
        var weak = await host.SendAsync("GET", "/about", r => r.Headers.IfNoneMatch = "W/" + etag, ct);
        var any = await host.SendAsync("GET", "/about", r => r.Headers.IfNoneMatch = "*", ct);
        var other = await host.SendAsync("GET", "/about", r => r.Headers.IfNoneMatch = "\"nope\"", ct);

        _ = await Assert.That(get.Status).IsEqualTo(200);
        _ = await Assert.That(get.Headers.ContentType.ToString()).IsEqualTo("text/html; charset=utf-8");
        _ = await Assert.That(get.Headers.ContentLength).IsEqualTo(Encoding.UTF8.GetByteCount(get.Body));
        _ = await Assert.That(get.Headers.CacheControl.ToString()).StartsWith("public, max-age=");
        _ = await Assert.That(get.Headers.CacheControl.ToString()).EndsWith(", must-revalidate");
        _ = await Assert.That(etag.Length).IsEqualTo(34);
        _ = await Assert.That(head.Body).IsEmpty();
        _ = await Assert.That(head.Headers.ETag.ToString()).IsEqualTo(etag);
        _ = await Assert.That(head.Headers.ContentLength).IsEqualTo(get.Headers.ContentLength);
        foreach (var notModified in new[] { same, weak, any })
        {
            _ = await Assert.That(notModified.Status).IsEqualTo(304);
            _ = await Assert.That(notModified.Body).IsEmpty();
        }

        _ = await Assert.That(other.Status).IsEqualTo(200);
    }

    [Test]
    public async Task UnknownAndDraftAddresses_AreTheSameNotFoundPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var unknown = await host.GetAsync("/nothing", ct);
        var draft = await host.GetAsync("/secret", ct);
        var head = await host.SendAsync("HEAD", "/nothing", ct: ct);

        _ = await Assert.That(unknown.Status).IsEqualTo(404);
        _ = await Assert.That(unknown.Headers.CacheControl.ToString()).IsEqualTo("no-store");
        _ = await Assert.That(unknown.Body).IsNotEmpty();
        _ = await Assert.That(draft.Status).IsEqualTo(404);
        _ = await Assert.That(draft.Body).DoesNotContain("classified");
        _ = await Assert.That(head.Body).IsEmpty();
    }

    [Test]
    public async Task Draft_IsShownOnlyToAPermittedRequestAndNeverStored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var preview = await host.SendAsync("GET", "/secret", r => r.Headers["X-Editor"] = "1", ct);
        var moved = await host.SendAsync("GET", "/secret/", r => r.Headers["X-Editor"] = "1", ct);
        var after = await host.GetAsync("/secret", ct);

        _ = await Assert.That(preview.Status).IsEqualTo(200);
        _ = await Assert.That(preview.Body).Contains("classified");
        _ = await Assert.That(preview.Headers.CacheControl.ToString()).IsEqualTo("no-store, private");
        _ = await Assert.That(preview.Headers.ETag.ToString()).IsEmpty();
        _ = await Assert.That(moved.Status).IsEqualTo(301);
        _ = await Assert.That(moved.Headers.Location.ToString()).IsEqualTo("/secret");
        _ = await Assert.That(moved.Headers.CacheControl.ToString()).IsEqualTo("no-store, private");
        _ = await Assert.That(after.Status).IsEqualTo(404);
    }

    [Test]
    public async Task Media_IsDeliveredFromTheStoreOrABare404(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);
        _ = await host.Assets.SaveAsync(
            new AssetPath("media/a.txt"),
            new MemoryStream("asset"u8.ToArray()),
            "text/plain",
            null,
            ct
        );

        var found = await host.GetAsync("/media/a.txt", ct);
        var missing = await host.GetAsync("/media/b.txt", ct);
        var traversal = await host.GetAsync("/media/%2e%2e/a.txt", ct);

        _ = await Assert.That(found.Body).IsEqualTo("asset");
        foreach (var response in new[] { missing, traversal })
        {
            _ = await Assert.That(response.Status).IsEqualTo(404);
            _ = await Assert.That(response.Body).IsEmpty();
            _ = await Assert.That(response.Headers.CacheControl.ToString()).IsEqualTo("no-store");
        }
    }

    [Test]
    public async Task Search_IsNeverIndexedAndAResultIsNeverStored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var form = await host.GetAsync("/search", ct);
        var result = await host.GetAsync("/search?q=world", ct);

        _ = await Assert.That(form.Headers["X-Robots-Tag"].ToString()).IsEqualTo("noindex, nofollow");
        _ = await Assert.That(form.Headers.ETag.ToString()).IsNotEmpty();
        _ = await Assert.That(result.Status).IsEqualTo(200);
        _ = await Assert.That(result.Headers["X-Robots-Tag"].ToString()).IsEqualTo("noindex, nofollow");
        _ = await Assert.That(result.Headers.CacheControl.ToString()).IsEqualTo("no-store");
        _ = await Assert.That(result.Headers.ETag.ToString()).IsEmpty();
    }

    [Test]
    public async Task Document_CarriesItsOwnContentType(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var feed = await host.GetAsync("/feed.xml", ct);

        _ = await Assert.That(feed.Status).IsEqualTo(200);
        _ = await Assert.That(feed.Headers.ContentType.ToString()).Contains("xml");
    }
}
