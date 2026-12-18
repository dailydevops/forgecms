namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class AssetUsageTests
{
    private static readonly string[] AssetNames = ["logo.png", "a b.png"];
    private static readonly string[] PageNames = ["e", "c", "a", "d", "b"];

    private static Task<RoutingHost> StartAsync(
        IReadOnlyList<SeedPage> pages,
        Action<IServiceCollection>? services = null,
        CancellationToken ct = default
    ) => RoutingHost.StartAsync(StandardSite.Collections(), pages, services: services, cancellationToken: ct);

    // A checker of its own: its state is not touched by the notifications of the host; the debounce is long unless a test needs the loop.
    private static ContentLinkChecker NewChecker(RoutingHost host, TimeSpan? debounce = null) =>
        new(
            host.Services.GetRequiredService<IServiceScopeFactory>(),
            host.Services.GetRequiredService<IContentDiagnosticsSink>(),
            NullLogger<ContentLinkChecker>.Instance
        )
        {
            Debounce = debounce ?? TimeSpan.FromHours(1),
        };

    private static async Task<InMemoryAssetStore> LogoAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var assets = new InMemoryAssetStore();
        foreach (var name in AssetNames)
        {
            _ = await assets.SaveAsync(new AssetPath("media/" + name), new MemoryStream([1]), "image/png", null, ct);
        }

        return assets;
    }

    private static async Task<IReadOnlyList<string>> UsersAsync(
        ContentLinkChecker usage,
        string asset,
        CancellationToken ct
    ) => [.. (await usage.FindAsync(new AssetPath(asset), IAssetUsage.MaxLimit, ct)).Users.Select(u => u.Value)];

    [Test]
    public async Task AbsoluteAndEncodedReferences_AreFound_AndDraftPagesCount(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var assets = await LogoAsync(ct);
        await using var host = await StartAsync(
            [
                new SeedPage("pages/b.md", "B", "![x](/media/a%20b.png)"),
                new SeedPage("pages/a.md", "A", "[f](/media/logo.png) ![i](/media/logo.png)"),
                new SeedPage("pages/c.md", "C", "![x](/media/logo.png)", StandardSite.Meta(("draft", true))),
            ],
            s => s.AddSingleton<IAssetStore>(assets),
            ct
        );
        using var checker = NewChecker(host);
        await checker.RunAsync(ct);
        var usage = checker;

        var logo = await usage.FindAsync(new AssetPath("media/logo.png"), 10, ct);

        _ = await Assert.That(logo.Status).IsEqualTo(AssetUsageStatus.Current);
        _ = await Assert.That(logo.HasMore).IsFalse();
        _ = await Assert
            .That(string.Join(' ', logo.Users.Select(u => u.Value).ToArray()))
            .IsEqualTo("pages/a.md pages/c.md");
        _ = await Assert.That(string.Join(' ', await UsersAsync(usage, "media/a b.png", ct))).IsEqualTo("pages/b.md");
    }

    [Test]
    public async Task MissingAssetAndInvalidTarget_AreNoUsers_AndUnknownAssetIsEmpty(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var assets = await LogoAsync(ct);
        await using var host = await StartAsync(
            [
                new SeedPage(
                    "pages/a.md",
                    "A",
                    "![x](/media/gone.png) ![y](/media/../secret.png) ![z](/media/%2e%2e/x.png)"
                ),
            ],
            s => s.AddSingleton<IAssetStore>(assets),
            ct
        );
        using var checker = NewChecker(host);
        await checker.RunAsync(ct);
        var usage = checker;

        var gone = await usage.FindAsync(new AssetPath("media/gone.png"), 5, ct);

        _ = await Assert.That(gone.Users).IsEmpty();
        _ = await Assert.That(gone.Status).IsEqualTo(AssetUsageStatus.Current);
        _ = await Assert.That(await UsersAsync(usage, "media/logo.png", ct)).IsEmpty();
        _ = await Assert.That(await UsersAsync(usage, "secret.png", ct)).IsEmpty();
    }

    [Test]
    public async Task PageLocalFiles_AreFound_RelativeFromFolderAndFilePages_OnceEach(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [
                new SeedPage("pages/docs/guide/index.md", "G", "![a](pic.png) ![b](./pic.png) [c](pic.png)"),
                new SeedPage("pages/docs/guide/pic.png", "pic"),
                new SeedPage("pages/docs/note.md", "N", "![a](guide/pic.png)"),
            ],
            ct: ct
        );
        using var checker = NewChecker(host);
        await checker.RunAsync(ct);

        var users = await UsersAsync(checker, "pages/docs/guide/pic.png", ct);

        _ = await Assert.That(string.Join(' ', users)).IsEqualTo("pages/docs/guide/index.md pages/docs/note.md");
    }

    [Test]
    public async Task LimitAndHasMore_AndOrder(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var assets = await LogoAsync(ct);
        await using var host = await StartAsync(
            [.. PageNames.Select(n => new SeedPage($"pages/{n}.md", n, "![x](/media/logo.png)"))],
            s => s.AddSingleton<IAssetStore>(assets),
            ct
        );
        using var checker = NewChecker(host);
        await checker.RunAsync(ct);
        var usage = checker;

        var two = await usage.FindAsync(new AssetPath("media/logo.png"), 2, ct);
        var all = await usage.FindAsync(new AssetPath("media/logo.png"), 5, ct);

        _ = await Assert
            .That(string.Join(' ', two.Users.Select(u => u.Value).ToArray()))
            .IsEqualTo("pages/a.md pages/b.md");
        _ = await Assert.That(two.HasMore).IsTrue();
        _ = await Assert.That(all.Users.Count).IsEqualTo(5);
        _ = await Assert.That(all.HasMore).IsFalse();
        _ = await Assert.That(all.Users[4].Value).IsEqualTo("pages/e.md");
    }

    [Test]
    public async Task PerAssetBound_KeepsTheSmallestPaths_AndFlagsMore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var assets = await LogoAsync(ct);
        await using var host = await StartAsync(
            [.. PageNames.Select(n => new SeedPage($"pages/{n}.md", n, "![x](/media/logo.png)"))],
            s => s.AddSingleton<IAssetStore>(assets),
            ct
        );
        using var checker = new ContentLinkChecker(
            host.Services.GetRequiredService<IServiceScopeFactory>(),
            host.Services.GetRequiredService<IContentDiagnosticsSink>(),
            NullLogger<ContentLinkChecker>.Instance
        )
        {
            MaxUsersPerAsset = 3,
        };
        await checker.RunAsync(ct);

        var result = await ((IAssetUsage)checker).FindAsync(new AssetPath("media/logo.png"), 100, ct);

        _ = await Assert
            .That(string.Join(' ', result.Users.Select(u => u.Value).ToArray()))
            .IsEqualTo("pages/a.md pages/b.md pages/c.md");
        _ = await Assert.That(result.HasMore).IsTrue();
        _ = await Assert.That(result.Status).IsEqualTo(AssetUsageStatus.Current);
    }

    [Test]
    [Arguments(1, 10)]
    [Arguments(10, 1)]
    public async Task GlobalBounds_YieldIncomplete(int maxPairs, int maxAssets, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var assets = await LogoAsync(ct);
        await using var host = await StartAsync(
            [
                new SeedPage("pages/a.md", "A", "![x](/media/logo.png) ![y](/media/a%20b.png)"),
                new SeedPage("pages/b.md", "B", "![x](/media/logo.png)"),
            ],
            s => s.AddSingleton<IAssetStore>(assets),
            ct
        );
        using var checker = new ContentLinkChecker(
            host.Services.GetRequiredService<IServiceScopeFactory>(),
            host.Services.GetRequiredService<IContentDiagnosticsSink>(),
            NullLogger<ContentLinkChecker>.Instance
        )
        {
            MaxPairs = maxPairs,
            MaxAssets = maxAssets,
        };
        await checker.RunAsync(ct);

        var result = await ((IAssetUsage)checker).FindAsync(new AssetPath("media/logo.png"), 10, ct);

        _ = await Assert.That(result.Status).IsEqualTo(AssetUsageStatus.Incomplete);
    }

    [Test]
    public async Task NotReady_BeforeTheFirstPass_StaleAfterAChange_CurrentWithNewUsersAfterTheNextPass(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var assets = await LogoAsync(ct);
        var store = new ToggleStore();
        await using var host = await StartAsync(
            [new SeedPage("pages/a.md", "A", "text")],
            s => s.AddSingleton<IContentStore>(store).AddSingleton<IAssetStore>(assets),
            ct
        );
        store.Inner = host.Parts.Store;
        using var checker = NewChecker(host, TimeSpan.FromMilliseconds(10));
        var usage = checker;
        var logo = new AssetPath("media/logo.png");

        _ = await Assert.That((await usage.FindAsync(logo, 5, ct)).Status).IsEqualTo(AssetUsageStatus.NotReady);
        await checker.RunAsync(ct);
        _ = await Assert.That((await usage.FindAsync(logo, 5, ct)).Status).IsEqualTo(AssetUsageStatus.Current);

        _ = await host.UpdateBodyAsync("pages/a.md", "![x](/media/logo.png)", ct);
        // Every pass waits in the store until released, so the one that evaluates the change cannot finish before the assertion, whatever the scheduling.
        store.Hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
        checker.Request();
       
        _ = await Assert.That((await usage.FindAsync(logo, 5, ct)).Status).IsEqualTo(AssetUsageStatus.Stale);
        store.Hold.SetResult();

        var until = DateTime.UtcNow.AddSeconds(15);
        AssetUsageResult result;
        do
        {
            await Task.Delay(20, ct);
            result = await usage.FindAsync(logo, 5, ct);
        } while (result.Status != AssetUsageStatus.Current && DateTime.UtcNow < until);

        _ = await Assert.That(result.Status).IsEqualTo(AssetUsageStatus.Current);
        _ = await Assert.That(string.Join(' ', result.Users.Select(u => u.Value).ToArray())).IsEqualTo("pages/a.md");
    }

    [Test]
    public async Task AFailedPass_KeepsThePreviousMap(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var assets = await LogoAsync(ct);
        var store = new ToggleStore();
        await using var host = await StartAsync(
            [new SeedPage("pages/a.md", "A", "![x](/media/logo.png)")],
            s => s.AddSingleton<IContentStore>(store).AddSingleton<IAssetStore>(assets),
            ct
        );
        store.Inner = host.Parts.Store;
        using var checker = NewChecker(host);
        await checker.RunAsync(ct);

        store.Fail = true;
        _ = await Assert.ThrowsAsync<IOException>(async () => await checker.RunAsync(ct));

        var result = await ((IAssetUsage)checker).FindAsync(new AssetPath("media/logo.png"), 5, ct);
        _ = await Assert.That(string.Join(' ', result.Users.Select(u => u.Value).ToArray())).IsEqualTo("pages/a.md");
        _ = await Assert.That(result.Status).IsEqualTo(AssetUsageStatus.Current);
    }

    [Test]
    public async Task APageThatCannotBeRead_MakesTheAnswerIncomplete(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var assets = await LogoAsync(ct);
        var store = new ToggleStore { FailPage = "pages/e.md" };
        await using var host = await StartAsync(
            [new SeedPage("pages/d.md", "D", "![x](/media/logo.png)"), new SeedPage("pages/e.md", "E", "text")],
            s => s.AddSingleton<IContentStore>(store).AddSingleton<IAssetStore>(assets),
            ct
        );
        store.Inner = host.Parts.Store;
        using var checker = NewChecker(host);
        await checker.RunAsync(ct);

        var result = await ((IAssetUsage)checker).FindAsync(new AssetPath("media/logo.png"), 5, ct);

        _ = await Assert.That(result.Status).IsEqualTo(AssetUsageStatus.Incomplete);
        _ = await Assert.That(result.Users.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Registration_ExposesTheCheckerAsIAssetUsage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([new SeedPage("pages/a.md", "A", "text")], ct: ct);

        _ = await Assert
            .That(host.Services.GetRequiredService<IAssetUsage>())
            .IsSameReferenceAs(host.Services.GetRequiredService<ContentLinkChecker>());
    }

    [Test]
    public async Task InvalidArguments_Throw(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([new SeedPage("pages/a.md", "A", "text")], ct: ct);
        using var checker = NewChecker(host);
        var usage = checker;
        var logo = new AssetPath("media/logo.png");

        _ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await usage.FindAsync(logo, 0, ct));
        _ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await usage.FindAsync(logo, 101, ct));
        _ = await Assert.ThrowsAsync<ArgumentException>(async () => await usage.FindAsync(default, 5, ct));
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await usage.FindAsync(logo, 5, new CancellationToken(true))
        );
    }

    private sealed class ToggleStore : IContentStore
    {
        public InMemoryContentStore? Inner { get; set; }

        public bool Fail { get; set; }

        public string? FailPage { get; init; }

        public TaskCompletionSource? Hold { get; set; }

        public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct) =>
            path.Value == FailPage ? throw new IOException("boom") : Inner!.GetAsync(path, ct);

        public async ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (Hold is { } hold)
            {
                await hold.Task.WaitAsync(ct);
            }

            return Fail ? throw new IOException("boom") : await Inner!.QueryAsync(query, ct);
        }

        public ValueTask<ContentItem> SaveAsync(
            ContentItem item,
            ContentVersion? expectedVersion,
            CancellationToken ct
        ) => Inner!.SaveAsync(item, expectedVersion, ct);

        public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
            Inner!.DeleteAsync(path, expectedVersion, ct);
    }
}
