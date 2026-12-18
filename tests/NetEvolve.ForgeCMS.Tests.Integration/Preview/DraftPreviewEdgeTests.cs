namespace NetEvolve.ForgeCMS.Tests.Integration.Preview;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Preview;
using NetEvolve.ForgeCMS.Rendering;

public class DraftPreviewEdgeTests
{
    private static PageRoute Draft(string path) =>
        new(new ContentPath(path), ContentId.New(), "pages", new Dictionary<string, object?>(), true, null);

    [Test]
    public async Task PreviewTarget_HasNoCacheKey(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var route = Draft("pages/draft.md");

        var preview = PageCacheKeys.KeyOf(new ContentTarget(route, false) { IsPreview = true });
        var plain = PageCacheKeys.KeyOf(new ContentTarget(route, false));

        _ = await Assert.That(preview).IsNull();
        _ = await Assert.That(plain).IsNotNull();
    }

    [Test]
    public async Task AuthorizerFailure_IsLoggedByTypeOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, authorizer, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;
        authorizer!.Throws = true;

        _ = await host.GetAsync("/draft", headers: PreviewHost.Editor, cancellationToken: ct);

        var warnings = host.Parts.Logs.Entries.Where(e => e.Level == LogLevel.Warning).ToList();
        _ = await Assert.That(warnings.Count).IsEqualTo(1);
        _ = await Assert.That(warnings[0].Message).Contains("InvalidOperationException");
        _ = await Assert.That(warnings[0].Message).DoesNotContain("backend");
        _ = await Assert.That(warnings[0].Exception).IsNull();
    }

    [Test]
    public async Task Gate_PassesCancellationThrough(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var services = new ServiceCollection()
            .AddSingleton<Abstractions.Preview.IPreviewAuthorizer>(new CancellingAuthorizer(cts))
            .BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        var gate = new PreviewGate(Microsoft.Extensions.Logging.Abstractions.NullLogger<PreviewGate>.Instance);

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            _ = await gate.MayPreviewAsync(context, cts.Token)
        );
    }

    [Test]
    public async Task DraftRedirect_WithAnInvalidTarget_AnswersPlain404WithoutAskingTheAuthorizer(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, authorizer, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;
        host.Parts.CountingIndex.Override("/old", new RouteRedirect("//evil.test/x", true));

        var response = await host.GetAsync("/old", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Header("Location")).IsEmpty();
        _ = await Assert.That(authorizer!.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task DraftWhoseContentVanished_AnswersThe404EvenForAPermittedUser(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;
        host.Parts.CountingIndex.Override("/ghost", Draft("pages/ghost.md"));

        var response = await host.GetAsync("/ghost", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store");
    }

    [Test]
    public async Task DraftFile_NotInTheAssetStore_AnswersThe404(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;

        var response = await host.GetAsync("/hidden/missing.png", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
    }

    [Test]
    public async Task DraftOverviewDecision_FallsBackTo404(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(ct);
        await using var scope = host;
        host.Parts.CountingIndex.Override("/odd", new RouteNotFound());

        var response = await host.GetAsync("/odd", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
    }

    private sealed class CancellingAuthorizer(CancellationTokenSource source) : Abstractions.Preview.IPreviewAuthorizer
    {
        public async ValueTask<bool> MayPreviewAsync(HttpContext context, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            await source.CancelAsync();
            ct.ThrowIfCancellationRequested();
            return true;
        }

        public ValueTask<bool> MayPreviewAsync(
            HttpContext context,
            Abstractions.Content.ContentItem item,
            CancellationToken ct
        ) => MayPreviewAsync(context, ct);
    }
}
