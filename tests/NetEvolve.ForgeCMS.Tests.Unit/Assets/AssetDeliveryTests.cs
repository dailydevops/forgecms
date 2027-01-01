namespace NetEvolve.ForgeCMS.Tests.Unit.Assets;

using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;

public class AssetDeliveryTests
{
    private static async Task<(bool Delivered, HttpContext Context, string Body)> DeliverAsync(
        string path,
        string type,
        Action<HttpRequest>? request = null,
        bool preview = false,
        TimeSpan? maxAge = null,
        string? ask = null,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        _ = await store.SaveAsync(
            new AssetPath(path),
            new MemoryStream(Encoding.UTF8.GetBytes("0123456789")),
            type,
            null,
            CancellationToken.None
        );
        var options = new ForgeCmsOptions();
        if (maxAge is { } age)
        {
            options.AssetCacheMaxAge = age;
        }

        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
        };
        context.Request.Method = "GET";
        context.Response.Body = new MemoryStream();
        request?.Invoke(context.Request);
        var delivery = new AssetDelivery(store, Options.Create(options), NullLogger<AssetDelivery>.Instance);
        var delivered = await delivery.DeliverAsync(context, new AssetPath(ask ?? path), default, preview);
        return (delivered, context, Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray()));
    }

    [Test]
    public async Task InlineType_IsServedWithCacheHeadersAndNoSniff(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (delivered, context, body) = await DeliverAsync(
            "media/a.png",
            "image/png; charset=binary",
            maxAge: TimeSpan.FromSeconds(90),
            ct: ct
        );

        var headers = context.Response.Headers;
        _ = await Assert.That(delivered).IsTrue();
        _ = await Assert.That(body).IsEqualTo("0123456789");
        _ = await Assert.That(context.Response.ContentType).IsEqualTo("image/png");
        _ = await Assert.That(headers.CacheControl.ToString()).IsEqualTo("public, max-age=90, must-revalidate");
        _ = await Assert.That(headers.XContentTypeOptions.ToString()).IsEqualTo("nosniff");
        _ = await Assert.That(headers.ETag.ToString()).Length().IsEqualTo(34);
        _ = await Assert.That(headers.LastModified.ToString()).IsNotEmpty();
        _ = await Assert.That(headers.ContentDisposition.ToString()).IsEmpty();
    }

    [Test]
    [Arguments("image/svg+xml")]
    [Arguments("text/html")]
    [Arguments("application/javascript")]
    public async Task ActiveType_IsSentAsADownload(string type, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (_, context, _) = await DeliverAsync("media/x/a\"b;c.svg", type, ct: ct);

        _ = await Assert.That(context.Response.ContentType).IsEqualTo("application/octet-stream");
        var disposition = context.Response.Headers.ContentDisposition.ToString();
        _ = await Assert.That(disposition).StartsWith("attachment; filename=a_b_c.svg");
    }

    [Test]
    public async Task NegativeMaxAge_IsSentAsZero(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (_, context, _) = await DeliverAsync("media/a.png", "image/png", maxAge: TimeSpan.FromSeconds(-5), ct: ct);

        _ = await Assert
            .That(context.Response.Headers.CacheControl.ToString())
            .IsEqualTo("public, max-age=0, must-revalidate");
    }

    [Test]
    public async Task Preview_IsNeverStoredAndCarriesNoValidators(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (_, context, _) = await DeliverAsync("media/a.png", "image/png", preview: true, ct: ct);

        _ = await Assert.That(context.Response.Headers.CacheControl.ToString()).IsEqualTo("no-store, private");
        _ = await Assert.That(context.Response.Headers.ETag.ToString()).IsEmpty();
        _ = await Assert.That(context.Response.Headers.LastModified.ToString()).IsEmpty();
    }

    [Test]
    public async Task ByteRange_IsHonouredAndOtherUnitsAreIgnored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var bytes = await DeliverAsync("media/a.mp4", "video/mp4", r => r.Headers.Range = "bytes=2-4", ct: ct);
        var upper = await DeliverAsync("media/a.mp4", "video/mp4", r => r.Headers.Range = "BYTES=2-4", ct: ct);
        var other = await DeliverAsync("media/a.mp4", "video/mp4", r => r.Headers.Range = "items=2-4", ct: ct);

        _ = await Assert.That(bytes.Context.Response.StatusCode).IsEqualTo(206);
        _ = await Assert.That(bytes.Body).IsEqualTo("234");
        _ = await Assert.That(upper.Body).IsEqualTo("234");
        _ = await Assert.That(other.Context.Response.StatusCode).IsEqualTo(200);
        _ = await Assert.That(other.Body).IsEqualTo("0123456789");
    }

    [Test]
    public async Task MissingAsset_WritesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (delivered, context, body) = await DeliverAsync("media/a.png", "image/png", ask: "media/b.png", ct: ct);

        _ = await Assert.That(delivered).IsFalse();
        _ = await Assert.That(body).IsEmpty();
        _ = await Assert.That(context.Response.Headers.Count).IsEqualTo(0);
    }

    [Test]
    [Arguments("application/pdf", "application/pdf")]
    [Arguments("application/json", "application/json")]
    [Arguments("application/zip", "application/zip")]
    [Arguments("application/font-woff", "application/font-woff")]
    [Arguments("application/vnd.ms-fontobject", "application/vnd.ms-fontobject")]
    [Arguments("text/plain; charset=utf-8", "text/plain")]
    [Arguments("TEXT/CSV", "TEXT/CSV")]
    [Arguments("image/png", "image/png")]
    [Arguments("audio/mpeg", "audio/mpeg")]
    [Arguments("video/webm", "video/webm")]
    [Arguments("font/woff2", "font/woff2")]
    public async Task ContentTypes_AllowedInline(string stored, string expected)
    {
        _ = await Assert.That(AssetContentTypes.TryGetInline(stored, out var type)).IsTrue();
        _ = await Assert.That(type).IsEqualTo(expected);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("nonsense")]
    [Arguments("image/*")]
    [Arguments("*/*")]
    [Arguments("image/svg+xml")]
    [Arguments("image/svg")]
    [Arguments("application/atom+XML")]
    [Arguments("text/html")]
    public async Task ContentTypes_NeverInline(string? stored)
    {
        _ = await Assert.That(AssetContentTypes.TryGetInline(stored, out var type)).IsFalse();
        _ = await Assert.That(type).IsEqualTo("application/octet-stream");
    }

    [Test]
    [Arguments("/media", true)]
    [Arguments("/media/a", true)]
    [Arguments("/mediathek", false)]
    [Arguments("/Media/a", false)]
    [Arguments("/a/media", false)]
    public async Task IsMedia_MatchesTheWholeSegment(string path, bool expected) =>
        _ = await Assert.That(AssetAddresses.IsMedia(path)).IsEqualTo(expected);

    [Test]
    public async Task TryParse_StripsTheLeadingSlash()
    {
        _ = await Assert.That(AssetAddresses.TryParse("/media/a/b.png", out var path)).IsTrue();
        _ = await Assert.That(path.Value).IsEqualTo("media/a/b.png");
    }

    [Test]
    [Arguments("/media")]
    [Arguments("/other/a.png")]
    [Arguments("/media/%2e%2e/a")]
    [Arguments("/media/%2E/a")]
    [Arguments("/media/a%2Fb")]
    [Arguments("/media/a%5Cb")]
    [Arguments("/media/../secret")]
    [Arguments("/media/./a")]
    [Arguments("/media//a")]
    [Arguments("/media/a/")]
    [Arguments("/media/a\\b")]
    [Arguments("/media/a\nb")]
    public async Task TryParse_RejectsTraversalAndEncodedSeparators(string path) =>
        _ = await Assert.That(AssetAddresses.TryParse(path, out _)).IsFalse();
}
