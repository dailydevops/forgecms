namespace NetEvolve.ForgeCMS.Tests.Integration.Preview;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class ItemAwarePreviewTests
{
    private const string AsHeader = "X-Test-Subject";

    private static async Task<RoutingHost> StartAsync(IPreviewAuthorizer authorizer, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [
                .. StandardSite.Pages(),
                new SeedPage("pages/mine.md", "Mine", "Mine body", StandardSite.Meta(("draft", true))),
                new SeedPage("pages/theirs.md", "Theirs", "Theirs body", StandardSite.Meta(("draft", true))),
                new SeedPage("pages/nobody.md", "Nobody", "Nobody body", StandardSite.Meta(("draft", true))),
            ],
            services: s => s.AddSingleton(authorizer),
            cancellationToken: ct
        );
        await OwnAsync(host, "pages/mine.md", "user-me", ct);
        await OwnAsync(host, "pages/theirs.md", "user-other", ct);
        return host;
    }

    private static async Task OwnAsync(RoutingHost host, string path, string owner, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var current = (await host.Parts.Store.GetAsync(new ContentPath(path), ct))!;
        _ = await host.Parts.Store.SaveAsync(current with { OwnerId = owner }, current.Version, ct);
    }

    private static void As(IHeaderDictionary headers) => headers[AsHeader] = "user-me";

    [Test]
    public async Task ItemAwareAuthorizer_ShowsOnlyTheOwnDraft(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(new OwnerAuthorizer(), ct);

        var mine = await host.GetAsync("/mine", headers: As, cancellationToken: ct);
        var theirs = await host.GetAsync("/theirs", headers: As, cancellationToken: ct);
        var nobody = await host.GetAsync("/nobody", headers: As, cancellationToken: ct);
        var anonymous = await host.GetAsync("/mine", cancellationToken: ct);

        _ = await Assert.That(mine.Status).IsEqualTo(200);
        _ = await Assert.That(mine.Body).Contains("Mine body");
        _ = await Assert.That(theirs.Status).IsEqualTo(404);
        _ = await Assert.That(theirs.Body).DoesNotContain("Theirs body");
        _ = await Assert.That(nobody.Status).IsEqualTo(404);
        _ = await Assert.That(anonymous.Status).IsEqualTo(404);
    }

    [Test]
    [Arguments("/hidden/file.png", 200, "user-me")]
    [Arguments("/hidden/file.png", 404, "user-other")]
    [Arguments("/hidden", 301, "user-me")]
    [Arguments("/hidden", 404, "user-other")]
    public async Task FileBesideADraftAndFolderRedirect_AreDecidedThroughTheOwnerOfThePage(
        string path,
        int status,
        string owner,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct, custom: new OwnerAuthorizer());
        await using var scope = host;
        await OwnAsync(host, "pages/hidden/index.md", owner, ct);

        var response = await host.GetAsync(path, headers: As, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(status);
    }

    [Test]
    public async Task DraftWithoutDeterminableItem_IsNotFoundAndTheAuthorizerIsNotAsked(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, authorizer, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;
        host.Parts.CountingIndex.Override("/loose.png", new PageAssetRoute(new AssetPath("loose.png"), true));
        host.Parts.CountingIndex.Override("/old", new RouteRedirect("/nowhere", true));

        var file = await host.GetAsync("/loose.png", headers: PreviewHost.Editor, cancellationToken: ct);
        var redirect = await host.GetAsync("/old", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(file.Status).IsEqualTo(404);
        _ = await Assert.That(redirect.Status).IsEqualTo(404);
        _ = await Assert.That(authorizer!.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task ItemAwareAuthorizer_ThatThrows_FailsClosed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(new ThrowingItemAuthorizer(), ct);

        var response = await host.GetAsync("/mine", headers: As, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
    }

    private sealed class OwnerAuthorizer : IPreviewAuthorizer
    {
        public ValueTask<bool> MayPreviewAsync(HttpContext context, CancellationToken ct) =>
            ValueTask.FromResult(false);

        public ValueTask<bool> MayPreviewAsync(HttpContext context, ContentItem item, CancellationToken ct) =>
            ValueTask.FromResult(
                context.Request.Headers[AsHeader].ToString() is { Length: > 0 } who && item.OwnerId == who
            );
    }

    private sealed class ThrowingItemAuthorizer : IPreviewAuthorizer
    {
        public ValueTask<bool> MayPreviewAsync(HttpContext context, CancellationToken ct) => ValueTask.FromResult(true);

        public ValueTask<bool> MayPreviewAsync(HttpContext context, ContentItem item, CancellationToken ct) =>
            throw new InvalidOperationException("down");
    }
}
