namespace NetEvolve.ForgeCMS.Tests.Unit.Preview;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Preview;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Routing;

public class PreviewGateTests
{
    private static readonly ContentPath Secret = new("pages/secret/index.md");
    private static readonly PreviewGate Gate = new(NullLogger<PreviewGate>.Instance);

    private sealed class Authorizer(bool allow, bool fail = false) : IPreviewAuthorizer
    {
        public List<ContentPath> Items { get; } = [];

        public ValueTask<bool> MayPreviewAsync(HttpContext context, CancellationToken ct) =>
            fail ? throw new InvalidOperationException("boom") : ValueTask.FromResult(allow);

        public ValueTask<bool> MayPreviewAsync(HttpContext context, ContentItem item, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Items.Add(item.Path);
            return MayPreviewAsync(context, ct);
        }
    }

    private static async Task<HttpContext> ContextAsync(
        IPreviewAuthorizer? authorizer,
        bool store = true,
        StubRouteIndex? index = null,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        var services = new ServiceCollection();
        if (authorizer is not null)
        {
            _ = services.AddSingleton(authorizer);
        }

        if (store)
        {
            var content = new InMemoryContentStore();
            _ = await content.SaveAsync(
                new ContentItem
                {
                    Id = new ContentId(Guid.Parse("22222222-2222-2222-2222-222222222222")),
                    Collection = "pages",
                    Path = Secret,
                    Title = "Secret",
                    Draft = true,
                    Body = "x",
                    Metadata = new Dictionary<string, object?>(),
                },
                null,
                CancellationToken.None
            );
            _ = services.AddSingleton<IContentStore>(content);
        }

        if (index is not null)
        {
            _ = services.AddSingleton<IContentRouteIndex>(index);
        }

        return new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
    }

    private static Draft DraftOf(ContentPath? item, string? via = null) => new(Missing.Instance, item, via);

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TheAnswerOfTheAuthorizerDecides(bool allow, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var authorizer = new Authorizer(allow);
        var context = await ContextAsync(authorizer, ct: ct);

        _ = await Assert.That(await Gate.MayPreviewAsync(context, CancellationToken.None)).IsEqualTo(allow);
        _ = await Assert
            .That(await Gate.MayPreviewAsync(context, DraftOf(Secret), CancellationToken.None))
            .IsEqualTo(allow);
        _ = await Assert.That(authorizer.Items).IsEquivalentTo([Secret]);
    }

    [Test]
    public async Task WithoutAuthorizerOrStore_NothingIsPreviewed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var none = await ContextAsync(null, ct: ct);
        var noStore = await ContextAsync(new Authorizer(true), store: false, ct: ct);

        _ = await Assert.That(await Gate.MayPreviewAsync(none, CancellationToken.None)).IsFalse();
        _ = await Assert.That(await Gate.MayPreviewAsync(none, DraftOf(Secret), CancellationToken.None)).IsFalse();
        _ = await Assert.That(await Gate.MayPreviewAsync(noStore, DraftOf(Secret), CancellationToken.None)).IsFalse();
    }

    [Test]
    public async Task FailingAuthorizer_MeansNo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var context = await ContextAsync(new Authorizer(true, fail: true), ct: ct);

        _ = await Assert.That(await Gate.MayPreviewAsync(context, CancellationToken.None)).IsFalse();
        _ = await Assert.That(await Gate.MayPreviewAsync(context, DraftOf(Secret), CancellationToken.None)).IsFalse();
    }

    [Test]
    public async Task DraftWithoutADeterminableOrStoredItem_MeansNo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var context = await ContextAsync(new Authorizer(true), index: new StubRouteIndex(), ct: ct);

        _ = await Assert.That(await Gate.MayPreviewAsync(context, DraftOf(null), CancellationToken.None)).IsFalse();
        _ = await Assert
            .That(await Gate.MayPreviewAsync(context, DraftOf(null, "/unknown"), CancellationToken.None))
            .IsFalse();
        _ = await Assert
            .That(await Gate.MayPreviewAsync(context, DraftOf(new("pages/gone.md")), CancellationToken.None))
            .IsFalse();
    }

    [Test]
    public async Task RedirectDraft_IsDecidedByTheItemItsTargetResolvesTo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var index = new StubRouteIndex();
        index.Routes["/page"] = new PageRoute(
            Secret,
            new ContentId(Guid.NewGuid()),
            "pages",
            new Dictionary<string, object?>(),
            true,
            null
        );
        index.Routes["/file"] = new PageAssetRoute(new AssetPath("pages/secret/a.png"), true);
        var authorizer = new Authorizer(true);
        var context = await ContextAsync(authorizer, index: index, ct: ct);

        _ = await Assert.That(await Gate.MayPreviewAsync(context, DraftOf(null, "/page"), default)).IsTrue();
        _ = await Assert.That(await Gate.MayPreviewAsync(context, DraftOf(null, "/file"), default)).IsTrue();
        _ = await Assert.That(authorizer.Items).IsEquivalentTo([Secret, Secret]);
    }
}
