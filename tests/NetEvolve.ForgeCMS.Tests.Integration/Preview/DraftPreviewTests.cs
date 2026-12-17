namespace NetEvolve.ForgeCMS.Tests.Integration.Preview;

using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class DraftPreviewTests
{
    private static string Join(RoutingResponse response) =>
        $"{response.Status}|{string.Join('|', response.Headers.Where(h => h.Key != "Content-Length").OrderBy(h => h.Key, StringComparer.Ordinal).Select(h => $"{h.Key}={h.Value}"))}";

    private static string Normalize(RoutingResponse response, string path) =>
        Join(response) + "||" + response.Body.Replace(path, "{p}", StringComparison.Ordinal);

    private const string Unknown = "/zzzzzzzzzz1";

    [Test]
    public async Task PermittedUser_SeesTheDraftWithNoticeNoStoreAndNoEtag(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;

        var response = await host.GetAsync("/draft", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("Draft body").And.Contains("data-preview=\"yes\"");
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store, private");
        _ = await Assert.That(response.Headers.ContainsKey("ETag")).IsFalse();
        _ = await Assert.That(response.Header("Content-Type")).StartsWith("text/html");
    }

    [Test]
    public async Task PermittedPreview_ThenAnonymous_AnonymousGetsTheUnknownAddress404(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;
        var unknown = await host.GetAsync(Unknown, cancellationToken: ct);

        var preview = await host.GetAsync("/draft", headers: PreviewHost.Editor, cancellationToken: ct);
        var anonymous = await host.GetAsync("/draft", cancellationToken: ct);

        _ = await Assert.That(preview.Status).IsEqualTo(200);
        _ = await Assert.That(anonymous.Body).DoesNotContain("Draft body");
        _ = await Assert.That(Normalize(anonymous, "/draft")).IsEqualTo(Normalize(unknown, Unknown));
    }

    [Test]
    public async Task PreviewRequests_NeverUseThePageCache(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;

        _ = await host.GetAsync("/draft", headers: PreviewHost.Editor, cancellationToken: ct);
        var rendersAfterFirst = host.Parts.Counter.Renders;
        _ = await host.GetAsync("/draft", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(rendersAfterFirst).IsEqualTo(1);
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }

    [Test]
    public async Task PublishedPageInCache_PermittedUserGetsItWithPublicHeadersAndNoNotice(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, authorizer, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;
        var anonymous = await host.GetAsync("/about", cancellationToken: ct);

        var permitted = await host.GetAsync("/about", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(1);
        _ = await Assert.That(permitted.Body).IsEqualTo(anonymous.Body);
        _ = await Assert.That(permitted.Body).Contains("data-preview=\"no\"");
        _ = await Assert.That(permitted.Header("Cache-Control")).StartsWith("public");
        _ = await Assert.That(permitted.Header("ETag")).IsEqualTo(anonymous.Header("ETag"));
        _ = await Assert.That(authorizer!.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task Authorizer_IsNotAskedForPublishedOrUnknownAddresses(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, authorizer, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;

        _ = await host.GetAsync("/about", headers: PreviewHost.Editor, cancellationToken: ct);
        _ = await host.GetAsync("/posts/", headers: PreviewHost.Editor, cancellationToken: ct);
        _ = await host.GetAsync(Unknown, headers: PreviewHost.Editor, cancellationToken: ct);
        _ = await host.GetAsync("/media/none.png", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(authorizer!.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task Authorizer_IsAskedOnEveryDraftRequest_NoDecisionIsCached(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, authorizer, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;

        var first = await host.GetAsync("/draft", headers: PreviewHost.Editor, cancellationToken: ct);
        var second = await host.GetAsync("/draft", cancellationToken: ct);
        var third = await host.GetAsync("/draft", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(authorizer!.Calls).IsEqualTo(3);
        _ = await Assert.That(new[] { first.Status, second.Status, third.Status }).IsEquivalentTo([200, 404, 200]);
    }

    [Test]
    [Arguments("none")]
    [Arguments("anonymous")]
    [Arguments("throws")]
    [Arguments("denies")]
    public async Task FailClosed_AnswersByteForByteTheUnknownAddress404(string mode, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, authorizer, _) = await PreviewHost.StartAsync(ct, withAuthorizer: mode != "none");
        await using var scope = host;
        authorizer?.Throws = mode == "throws";
        authorizer?.Denies = mode == "denies";
        Action<Microsoft.AspNetCore.Http.IHeaderDictionary>? asEditor = mode == "anonymous" ? null : PreviewHost.Editor;

        var unknown = await host.GetAsync(Unknown, headers: asEditor, cancellationToken: ct);
        var draft = await host.GetAsync("/draft", headers: asEditor, cancellationToken: ct);
        var draftHead = await host.SendAsync("HEAD", "/draft", headers: asEditor, cancellationToken: ct);

        _ = await Assert.That(draft.Status).IsEqualTo(404);
        _ = await Assert.That(draftHead.Status).IsEqualTo(404);
        _ = await Assert.That(draft.Header("Location")).IsEmpty();
        _ = await Assert.That(draft.Header("WWW-Authenticate")).IsEmpty();
        _ = await Assert.That(draft.Body).DoesNotContain("Draft");
        _ = await Assert.That(Normalize(draft, "/draft")).IsEqualTo(Normalize(unknown, Unknown));
    }

    [Test]
    public async Task HeadAndConditionalRequests_OfAPreview_AreNeverAnswered304(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;

        var conditional = await host.GetAsync(
            "/draft",
            headers: h =>
            {
                PreviewHost.Editor(h);
                h.IfNoneMatch = "*";
                h.IfModifiedSince = DateTimeOffset.UtcNow.ToString("R");
            },
            cancellationToken: ct
        );
        var head = await host.SendAsync("HEAD", "/draft", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(conditional.Status).IsEqualTo(200);
        _ = await Assert.That(head.Status).IsEqualTo(200);
        _ = await Assert.That(head.Body).IsEmpty();
        _ = await Assert.That(head.Header("Cache-Control")).IsEqualTo("no-store, private");
        _ = await Assert.That(head.Headers.ContainsKey("ETag")).IsFalse();
    }

    [Test]
    public async Task DraftPermalinkRedirect_IsRevealedOnlyToAPermittedRequest(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;
        var unknown = await host.GetAsync(Unknown, cancellationToken: ct);

        var permitted = await host.GetAsync("/wip", "?ref=a", PreviewHost.Editor, ct);
        var anonymous = await host.GetAsync("/wip", cancellationToken: ct);
        var target = await host.GetAsync("/hidden/place", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(permitted.Status).IsEqualTo(301);
        _ = await Assert.That(permitted.Header("Location")).IsEqualTo("/hidden/place?ref=a");
        _ = await Assert.That(permitted.Header("Cache-Control")).IsEqualTo("no-store, private");
        _ = await Assert.That(target.Status).IsEqualTo(200);
        _ = await Assert.That(target.Body).Contains("WIP body");
        _ = await Assert.That(Normalize(anonymous, "/wip")).IsEqualTo(Normalize(unknown, Unknown));
    }

    [Test]
    public async Task DraftTrailingSlash_MovesOnlyForAPermittedRequest(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;
        var unknown = await host.GetAsync(Unknown + "/", cancellationToken: ct);

        var permitted = await host.GetAsync("/draft/", headers: PreviewHost.Editor, cancellationToken: ct);
        var anonymous = await host.GetAsync("/draft/", cancellationToken: ct);

        _ = await Assert.That(permitted.Status).IsEqualTo(301);
        _ = await Assert.That(permitted.Header("Location")).IsEqualTo("/draft");
        _ = await Assert.That(permitted.Header("Cache-Control")).IsEqualTo("no-store, private");
        _ = await Assert.That(Normalize(anonymous, "/draft/")).IsEqualTo(Normalize(unknown, Unknown + "/"));
    }

    [Test]
    public async Task DraftPageLocalFile_IsServedOnlyToAPermittedRequestWithNoStore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;
        var unknown = await host.GetAsync(Unknown + "/file.png", cancellationToken: ct);

        var permitted = await host.GetAsync("/hidden/file.png", headers: PreviewHost.Editor, cancellationToken: ct);
        var anonymous = await host.GetAsync("/hidden/file.png", cancellationToken: ct);

        _ = await Assert.That(permitted.Status).IsEqualTo(200);
        _ = await Assert.That(permitted.Body).IsEqualTo("secret-bytes");
        _ = await Assert.That(permitted.Header("Cache-Control")).IsEqualTo("no-store, private");
        _ = await Assert.That(permitted.Headers.ContainsKey("ETag")).IsFalse();
        _ = await Assert.That(permitted.Headers.ContainsKey("Last-Modified")).IsFalse();
        _ = await Assert.That(anonymous.Body).DoesNotContain("secret-bytes");
        _ = await Assert
            .That(Normalize(anonymous, "/hidden/file.png"))
            .IsEqualTo(Normalize(unknown, Unknown + "/file.png"));
    }

    [Test]
    public async Task OverviewsAndMenus_ShowPublishedContentOnly_EvenForAPermittedUser(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;

        var overview = await host.GetAsync("/posts/", headers: PreviewHost.Editor, cancellationToken: ct);
        var draft = await host.GetAsync("/draft", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(overview.Body).DoesNotContain("Draft post");
        _ = await Assert.That(overview.Body).Contains("data-preview=\"no\"");
        _ = await Assert.That(draft.Body).DoesNotContain("Draft post");
    }
}
