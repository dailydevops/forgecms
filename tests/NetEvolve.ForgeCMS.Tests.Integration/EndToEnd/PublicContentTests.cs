namespace NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

using System.Net;

/// <summary>Anonymous visitors (environment <c>Production</c>) against the sample started through the AppHost.</summary>
[NotInParallel("EndToEnd")] // one site start at a time: each start builds the sample and a 2-core runner is easily starved
public class PublicContentTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);

    [Test]
    public async Task PageAndPost_AreServedAsHtml(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var site = new E2ESite("Production");
        await site.StartAsync(cancellationToken);

        using var start = await site.GetAsync("/", cancellationToken);
        using var about = await site.GetAsync("/about", cancellationToken);
        using var post = await site.GetAsync("/posts/first-post", cancellationToken);

        _ = await Assert.That(start.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(start.Content.Headers.ContentType?.MediaType).IsEqualTo("text/html");
        _ = await Assert.That(await start.Content.ReadAsStringAsync(cancellationToken)).Contains("<h1>Start</h1>");
        _ = await Assert.That(about.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert
            .That(await about.Content.ReadAsStringAsync(cancellationToken))
            .Contains("About single file marker.");
        _ = await Assert.That(post.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(await post.Content.ReadAsStringAsync(cancellationToken)).Contains("Post body marker.");
    }

    [Test]
    public async Task UnknownAddressAndDraft_AnswerTheSame404(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var site = new E2ESite("Production");
        await site.StartAsync(cancellationToken);

        using var draft = await site.GetAsync("/secret", cancellationToken);
        using var unknown = await site.GetAsync("/nosuch", cancellationToken);

        var draftBody = await draft.Content.ReadAsStringAsync(cancellationToken);
        var unknownBody = await unknown.Content.ReadAsStringAsync(cancellationToken);
        _ = await Assert.That(unknown.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        _ = await Assert.That(draft.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        _ = await Assert.That(draftBody.Replace("secret", "nosuch", StringComparison.Ordinal)).IsEqualTo(unknownBody);
        _ = await Assert.That(draftBody).DoesNotContain("Draft body marker.");
        _ = await Assert
            .That(draft.Headers.CacheControl?.ToString())
            .IsEqualTo(unknown.Headers.CacheControl?.ToString());
        _ = await Assert
            .That(draft.Content.Headers.ContentType?.ToString())
            .IsEqualTo(unknown.Content.Headers.ContentType?.ToString());
    }

    [Test]
    public async Task ContentRootOutsideTheProject_IsServed(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var site = new E2ESite("Production", root =>
            SiteContent.Write(root, "pages/outside-marker.md", "---\ntitle: Outside\n---\nOutside root marker.\n")
        );
        await site.StartAsync(cancellationToken);

        using var response = await site.GetAsync("/outside-marker", cancellationToken);

        _ = await Assert.That(Path.IsPathRooted(site.Root)).IsTrue();
        _ = await Assert
            .That(site.Root.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.Ordinal))
            .IsTrue();
        _ = await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert
            .That(await response.Content.ReadAsStringAsync(cancellationToken))
            .Contains("Outside root marker.");
    }

    [Test]
    public async Task Lookup_FollowsTheFileLayoutRules(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var site = new E2ESite("Production", root =>
        {
            SiteContent.Write(root, "pages/dual.md", "---\ntitle: Dual\n---\nLoser file marker.\n");
            SiteContent.Write(root, "pages/dual/index.md", "---\ntitle: Dual\n---\nWinner folder marker.\n");
        });
        await site.StartAsync(cancellationToken);

        using var dual = await site.GetAsync("/dual/", cancellationToken);
        using var single = await site.GetAsync("/about/", cancellationToken);
        using var folder = await site.GetAsync("/team", cancellationToken);
        using var overview = await site.GetAsync("/auto/", cancellationToken);
        using var photo = await site.GetAsync("/team/photo.png", cancellationToken);

        var dualBody = await dual.Content.ReadAsStringAsync(cancellationToken);
        _ = await Assert.That(dual.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(dualBody).Contains("Winner folder marker.");
        _ = await Assert.That(dualBody).DoesNotContain("Loser file marker.");
        _ = await Assert.That(await site.WaitForLogAsync("dual.md", Wait, cancellationToken)).IsTrue();
        _ = await Assert.That(single.StatusCode).IsEqualTo(HttpStatusCode.MovedPermanently);
        _ = await Assert.That(single.Headers.Location?.OriginalString).IsEqualTo("/about");
        _ = await Assert.That(folder.StatusCode).IsEqualTo(HttpStatusCode.MovedPermanently);
        _ = await Assert.That(folder.Headers.Location?.OriginalString).IsEqualTo("/team/");
        _ = await Assert.That(overview.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(await overview.Content.ReadAsStringAsync(cancellationToken)).Contains("One");
        _ = await Assert.That(photo.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Assets_AreServedWithTypeEtagAndConditionalAnswer(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var site = new E2ESite("Production");
        await site.StartAsync(cancellationToken);

        using var photo = await site.GetAsync("/team/photo.png", cancellationToken);
        var etag = photo.Headers.ETag?.ToString();
        using var conditional = await site.GetAsync(
            "/team/photo.png",
            cancellationToken,
            ("If-None-Match", etag ?? "x")
        );
        using var unknownType = await site.GetAsync("/team/notes.xyz", cancellationToken);
        using var media = await site.GetAsync("/media/logo.png", cancellationToken);

        _ = await Assert.That(photo.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(photo.Content.Headers.ContentType?.MediaType).IsEqualTo("image/png");
        _ = await Assert.That(etag).IsNotNull();
        _ = await Assert.That(conditional.StatusCode).IsEqualTo(HttpStatusCode.NotModified);
        _ = await Assert.That(unknownType.Content.Headers.ContentType?.MediaType).IsEqualTo("application/octet-stream");
        _ = await Assert.That(unknownType.Content.Headers.ContentDisposition?.DispositionType).IsEqualTo("attachment");
        _ = await Assert.That(media.StatusCode).IsEqualTo(HttpStatusCode.OK);
        _ = await Assert.That(media.Content.Headers.ContentType?.MediaType).IsEqualTo("image/png");
    }
}
