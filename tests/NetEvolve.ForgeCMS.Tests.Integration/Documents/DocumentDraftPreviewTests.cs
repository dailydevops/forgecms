namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class DocumentDraftPreviewTests
{
    private const string AsHeader = "X-Test-Subject";

    private static async Task<RoutingHost> StartAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var host = await DocumentHost.StartAsync(
            [
                new SeedPage(
                    "pages/secret.md",
                    "Secret",
                    "hidden draft",
                    StandardSite.Meta(("permalink", "/map.txt"), ("draft", true))
                ),
            ],
            new TestDocumentState(),
            [DocumentHost.Text("/map.txt")],
            services: s => s.AddSingleton<IPreviewAuthorizer>(new OwnerOnly()),
            ct: ct
        );
        var current = (await host.Parts.Store.GetAsync(new ContentPath("pages/secret.md"), ct))!;
        _ = await host.Parts.Store.SaveAsync(current with { OwnerId = "user-me" }, current.Version, ct);
        return host;
    }

    private static void Owner(IHeaderDictionary headers) => headers[AsHeader] = "user-me";

    private static void Other(IHeaderDictionary headers) => headers[AsHeader] = "user-other";

    [Test]
    public async Task Public_GetsTheDocument(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/map.txt", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo("text/plain; charset=utf-8");
        _ = await Assert.That(response.Body).DoesNotContain("hidden draft");
    }

    [Test]
    public async Task VisitorWhoMayPreviewThatDraft_GetsTheDraft_WithPreviewHeaders(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/map.txt", headers: Owner, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("hidden draft");
        _ = await Assert.That(response.Header("Content-Type")).StartsWith("text/html");
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store, private");
    }

    [Test]
    public async Task SignedInVisitorWithoutTheRight_GetsTheDocument(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/map.txt", headers: Other, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo("text/plain; charset=utf-8");
        _ = await Assert.That(response.Body).DoesNotContain("hidden draft");
    }

    private sealed class OwnerOnly : IPreviewAuthorizer
    {
        public ValueTask<bool> MayPreviewAsync(HttpContext context, CancellationToken ct) =>
            ValueTask.FromResult(false);

        public ValueTask<bool> MayPreviewAsync(HttpContext context, ContentItem item, CancellationToken ct) =>
            ValueTask.FromResult(context.Request.Headers.TryGetValue(AsHeader, out var who) && who == item.OwnerId);
    }
}
