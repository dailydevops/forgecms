namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class ContentDraftCheckTests
{
    private static readonly SeedPage[] Targets =
    [
        new("pages/about.md", "About", "about"),
        new("pages/secret.md", "Secret", "hidden", StandardSite.Meta(("draft", true))),
        new("pages/docs/guide/index.md", "Guide", "g"),
        new("pages/docs/guide/pic.png", "pic"),
        new("pages/docs/note.md", "Note", "n"),
        new("pages/docs/other.md", "Other", "o"),
    ];

    private static Task<RoutingHost> StartAsync(
        string body,
        CancellationToken ct,
        Action<Microsoft.Extensions.DependencyInjection.IServiceCollection>? services = null
    ) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(),
            [new SeedPage("pages/d.md", "D", body), .. Targets],
            services: services,
            cancellationToken: ct
        );

    private static ValueTask<IReadOnlyList<ContentDiagnosticEntry>> CheckAsync(
        RoutingHost host,
        string path,
        string markdown,
        string? permalink,
        CancellationToken ct
    ) =>
        host
            .Services.GetRequiredService<IContentDraftCheck>()
            .CheckAsync(new ContentPath(path), markdown, permalink, ct);

    [Test]
    public async Task DraftAndStoredFile_YieldTheSameEntries_ForLinksAndAssets(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body =
            "Line one\n\nSee [gone](/nowhere) and [ok](/about).\n\n![img](/media/gone.png) ![local](pic.png) [rel](missing) [bad](/a%2f..%2fb) [draft](/secret)";
        await using var host = await StartAsync(body, ct);
        await host.Services.GetRequiredService<ContentLinkChecker>().RunAsync(ct);
        var stored = host.Services.GetRequiredService<IContentDiagnostics>().GetEntries("pages/d.md");

        var draft = await CheckAsync(host, "pages/d.md", body, null, ct);

        _ = await Assert.That(stored.Count).IsGreaterThan(3);
        _ = await Assert
            .That(draft.Select(e => (e.Code, e.SourcePath, e.Line, e.Column, e.Message)))
            .IsEquivalentTo(stored.Select(e => (e.Code, e.SourcePath, e.Line, e.Column, e.Message)));
        _ = await Assert.That(draft.All(e => e.Severity == ContentDiagnosticSeverity.Warning)).IsTrue();
        _ = await Assert.That(draft.Any(e => e.Message.Contains("line 3", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task RelativeReferences_OfAFolderPage_AndOfAFilePage_ResolveLikeInTheBackgroundPass(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);

        var folder = await CheckAsync(
            host,
            "pages/docs/guide/index.md",
            "![ok](pic.png) ![gone](gone.png) [up](../note)",
            null,
            ct
        );
        var file = await CheckAsync(
            host,
            "pages/docs/note.md",
            "[sibling](other) [folder](guide/) [gone](guide/gone)",
            null,
            ct
        );

        _ = await Assert.That(folder.Count).IsEqualTo(1);
        _ = await Assert.That(folder[0].Code).IsEqualTo(ContentDiagnosticCodes.BrokenAssetReference);
        _ = await Assert.That(folder[0].Message).Contains("gone.png");
        _ = await Assert.That(file.Count).IsEqualTo(1);
        _ = await Assert.That(file[0].Message).Contains("guide/gone");
    }

    [Test]
    public async Task RelativeReferences_OfANewFolderPage_ResolveAgainstTheFutureFolderAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);

        var entries = await CheckAsync(
            host,
            "pages/docs/fresh/index.md",
            "![gone](pic.png) [ok](../note) [ok2](../guide/pic.png) [up](../../about)",
            null,
            ct
        );

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Code).IsEqualTo(ContentDiagnosticCodes.BrokenAssetReference);
        _ = await Assert.That(entries[0].Severity).IsEqualTo(ContentDiagnosticSeverity.Warning);
        _ = await Assert.That(entries[0].Message).Contains("pic.png");
    }

    [Test]
    public async Task RelativeReferences_OfANewSingleFilePage_AreCheckedAgainstTheFutureAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);

        var entries = await CheckAsync(
            host,
            "pages/docs/brand-new.md",
            "[a](../about) [b](other) [c](guide/) [gone](../missing) [abs](/gone)",
            null,
            ct
        );

        _ = await Assert.That(entries.Count).IsEqualTo(2);
        _ = await Assert.That(entries.Any(e => e.Message.Contains("../missing", StringComparison.Ordinal))).IsTrue();
        _ = await Assert.That(entries.Any(e => e.Message.Contains("/gone", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task RelativeReferences_OfANewPage_UseTheDraftPermalink_AndIgnoreAnInvalidOne(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);

        // At /start/ the relative target `note` is /start/note (missing); at the derived /docs/ it is /docs/note.
        var moved = await CheckAsync(host, "pages/docs/brand-new.md", "[n](note)", "/start/", ct);
        var invalid = await CheckAsync(host, "pages/docs/brand-new.md", "[n](note)", "/a b", ct);

        _ = await Assert.That(moved.Count).IsEqualTo(1);
        _ = await Assert.That(moved[0].Code).IsEqualTo(ContentDiagnosticCodes.BrokenInternalLink);
        _ = await Assert.That(invalid.Select(e => e.Code)).IsEquivalentTo([ContentDiagnosticCodes.InvalidPermalink]);
    }

    [Test]
    public async Task RelativeReferences_OfAStoredPage_ResolveAgainstTheAddressItHasAfterSaving(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body = "[a](note) [b](/start/note)";
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [
                new SeedPage("pages/docs/p.md", "P", body, StandardSite.Meta(("permalink", "/start"))),
                new("pages/docs/note.md", "Note", "n"),
            ],
            cancellationToken: ct
        );
        await host.Services.GetRequiredService<ContentLinkChecker>().RunAsync(ct);
        var stored = host.Services.GetRequiredService<IContentDiagnostics>().GetEntries("pages/docs/p.md");

        var same = await CheckAsync(host, "pages/docs/p.md", body, "/start", ct);
        var removed = await CheckAsync(host, "pages/docs/p.md", body, null, ct);

        // Stored at /start: `note` is /note (missing) and /start/note is missing. Without the permalink the page is
        // saved at /docs/p, where `note` resolves.
        _ = await Assert.That(stored.Count).IsEqualTo(2);
        _ = await Assert
            .That(same.Select(e => (e.Code, e.Message)))
            .IsEquivalentTo(stored.Select(e => (e.Code, e.Message)));
        _ = await Assert.That(removed.Count).IsEqualTo(1);
        _ = await Assert.That(removed[0].Message).Contains("/start/note");
    }

    [Test]
    public async Task NewPage_WhoseDerivedAddressIsTaken_IsABlockingError(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);

        // pages/about/index.md would be /about/, the address of pages/about.md.
        var derived = await CheckAsync(host, "pages/about/index.md", "text", null, ct);
        // With a free permalink the derived address is still contested: indexing serves neither.
        var withPermalink = await CheckAsync(host, "pages/about/index.md", "text", "/fresh", ct);
        // A taken permalink is one entry, not two.
        var taken = await CheckAsync(host, "pages/brand-new.md", "text", "/about", ct);
        var free = await CheckAsync(host, "pages/brand-new.md", "text", null, ct);

        foreach (var entries in new[] { derived, withPermalink })
        {
            _ = await Assert.That(entries.Count).IsEqualTo(1);
            _ = await Assert.That(entries[0].Severity).IsEqualTo(ContentDiagnosticSeverity.Error);
            _ = await Assert.That(entries[0].Code).IsEqualTo(ContentDiagnosticCodes.DuplicateRoute);
        }

        _ = await Assert.That(taken.Select(e => e.Code)).IsEquivalentTo([ContentDiagnosticCodes.PermalinkCollision]);
        _ = await Assert.That(free).IsEmpty();
    }

    [Test]
    public async Task NewPage_WithAnAddressOfAMovedFileOfAnotherPage_IsABlockingError(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [
                new SeedPage("pages/a/index.md", "A", "x", StandardSite.Meta(("permalink", "/moved"))),
                new("pages/a/pic.png", "pic"),
            ],
            cancellationToken: ct
        );

        var entries = await CheckAsync(host, "pages/new.md", "text", "/moved/pic.png", ct);

        _ = await Assert.That(entries.Select(e => e.Code)).IsEquivalentTo([ContentDiagnosticCodes.PermalinkCollision]);
    }

    [Test]
    public async Task LinkToADraftPage_IsNotReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);

        _ = await Assert.That(await CheckAsync(host, "pages/d.md", "A [draft](/secret).", null, ct)).IsEmpty();
    }

    [Test]
    public async Task ExternalLinks_AreOnlyClassified_NoLookupAndNoRequest(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);
        var before = host.Parts.CountingIndex.Calls;
        var watch = Stopwatch.StartNew();

        var entries = await CheckAsync(
            host,
            "pages/d.md",
            "[a](http://127.0.0.1:1/x) [b](https://example.invalid/y) [c](mailto:a@example.invalid) [d](//cdn.invalid/z)",
            null,
            ct
        );

        _ = await Assert.That(entries).IsEmpty();
        _ = await Assert.That(host.Parts.CountingIndex.Calls).IsEqualTo(before);
        _ = await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task OversizedText_AndTooManyLinks_AreBounded(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);
        var many = string.Join(' ', Enumerable.Range(0, 3000).Select(i => $"[l](/missing/{i})"));
        var huge = string.Concat(Enumerable.Repeat("[l](/missing) ", 400_000));
        var watch = Stopwatch.StartNew();

        var manyEntries = await CheckAsync(host, "pages/d.md", many, null, ct);
        var hugeEntries = await CheckAsync(host, "pages/d.md", huge, null, ct);

        _ = await Assert.That(manyEntries.Count).IsEqualTo(200);
        _ = await Assert.That(hugeEntries.Count).IsLessThanOrEqualTo(200);
        _ = await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromSeconds(30));
    }

    [Test]
    public async Task Cancellation_IsHonored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await CheckAsync(host, "pages/d.md", "[l](/missing)", "/p", cts.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task NullMarkdown_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);

        _ = await Assert
            .That(async () => await CheckAsync(host, "pages/d.md", null!, null, ct))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Check_StoresNothing_AndReportsNothingToTheDiagnostics(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);
        var diagnostics = host.Services.GetRequiredService<IContentDiagnostics>();
        var versionBefore = (await host.Parts.Store.GetAsync(new ContentPath("pages/d.md"), ct))!.Version;

        _ = await CheckAsync(host, "pages/new.md", "[l](/missing) ![i](/media/x.png)", "/about", ct);
        _ = await CheckAsync(host, "pages/d.md", "[l](/missing)", "//evil", ct);

        _ = await Assert.That(diagnostics.GetEntries("pages/new.md")).IsEmpty();
        _ = await Assert.That(diagnostics.GetEntries("pages/d.md")).IsEmpty();
        _ = await Assert.That(diagnostics.DroppedCount).IsEqualTo(0);
        _ = await Assert.That(await host.Parts.Store.GetAsync(new ContentPath("pages/new.md"), ct)).IsNull();
        _ = await Assert
            .That((await host.Parts.Store.GetAsync(new ContentPath("pages/d.md"), ct))!.Version)
            .IsEqualTo(versionBefore);
    }

    [Test]
    public async Task HostileTextInLinkTargets_ComesBackCleaned(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);

        var entries = await CheckAsync(
            host,
            "pages/d.md",
            "[x](/evil\u202e\u200bend) ![y](/" + new string('a', 3000) + ")",
            null,
            ct
        );

        _ = await Assert.That(entries.Count).IsEqualTo(2);
        foreach (var entry in entries)
        {
            _ = await Assert.That(entry.Message.Any(c => char.IsControl(c) || c is '\u202e' or '\u200b')).IsFalse();
            _ = await Assert.That(entry.Message.Length).IsLessThanOrEqualTo(ContentDiagnosticText.MaxLength);
        }
    }

    [Test]
    [Arguments("//evil.example", "InvalidPermalink")]
    [Arguments("/a b", "InvalidPermalink")]
    [Arguments("/media/x", "InvalidPermalink")]
    [Arguments("", "InvalidPermalink")]
    [Arguments("/about", "PermalinkCollision")]
    [Arguments("/about/", "PermalinkCollision")]
    public async Task InvalidOrCollidingPermalink_IsABlockingError(string permalink, string code, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);

        var entries = await CheckAsync(host, "pages/d.md", "text", permalink, ct);

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Severity).IsEqualTo(ContentDiagnosticSeverity.Error);
        _ = await Assert.That(entries[0].Code).IsEqualTo(code);
        _ = await Assert.That(entries[0].SourcePath).IsEqualTo("pages/d.md");
    }

    [Test]
    public async Task OverlongPermalink_IsInvalid_WithoutAnyHostileTextInTheEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);

        var entries = await CheckAsync(host, "pages/d.md", "text", "/" + new string('a', 1_000_000), ct);

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Code).IsEqualTo(ContentDiagnosticCodes.InvalidPermalink);
        _ = await Assert.That(entries[0].Message.Length).IsLessThanOrEqualTo(ContentDiagnosticText.MaxLength);
    }

    [Test]
    public async Task ValidOrOwnPermalink_IsNoEntry_AndLinksAreStillChecked(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync("x", ct);

        _ = await Assert.That(await CheckAsync(host, "pages/d.md", "text", "/fresh", ct)).IsEmpty();
        _ = await Assert.That(await CheckAsync(host, "pages/d.md", "text", "/d", ct)).IsEmpty();
        var both = await CheckAsync(host, "pages/d.md", "[l](/missing)", "//x", ct);

        _ = await Assert
            .That(both.Select(e => e.Severity))
            .IsEquivalentTo([ContentDiagnosticSeverity.Error, ContentDiagnosticSeverity.Warning]);
    }

    private static ContentDraftCheck Standalone(IContentRouteIndex? index)
    {
        var services = new ServiceCollection();
        if (index is not null)
        {
            _ = services.AddSingleton(index);
        }

        return new(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ContentDraftCheck>.Instance
        );
    }

    [Test]
    public async Task WithoutARouteIndex_NothingCanBeChecked_AndNothingThrows(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var entries = await Standalone(null).CheckAsync(new ContentPath("pages/d.md"), "[l](/missing)", "/p", ct);

        _ = await Assert.That(entries).IsEmpty();
    }

    [Test]
    public async Task AFailingIndex_IsLoggedAndSwallowed_AndAnIncompleteAnswerStillBecomesAnEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var path = new ContentPath("pages/d.md");

        var incomplete = await Standalone(new StubIndex(new PermalinkValidation(false, null, null)))
            .CheckAsync(path, "plain", "/p", ct);
        var failing = await Standalone(new StubIndex(null)).CheckAsync(path, "[l](/missing)", "/p", ct);

        _ = await Assert.That(incomplete.Count).IsEqualTo(1);
        _ = await Assert.That(incomplete[0].Severity).IsEqualTo(ContentDiagnosticSeverity.Error);
        _ = await Assert.That(incomplete[0].Code).IsEqualTo(ContentDiagnosticCodes.InvalidPermalink);
        _ = await Assert.That(failing).IsEmpty();
    }

    private sealed class StubIndex(PermalinkValidation? validation) : IContentRouteIndex
    {
        public ValueTask<RouteResolution> ResolveAsync(string requestPath, CancellationToken ct) =>
            validation is null
                ? throw new InvalidOperationException("boom")
                : ValueTask.FromResult<RouteResolution>(RouteNotFound.Instance);

        public ValueTask<ContentAddress?> GetAddressAsync(ContentPath path, CancellationToken ct) =>
            ValueTask.FromResult<ContentAddress?>(null);

        public ValueTask<string?> GetOverviewAddressAsync(string collection, CancellationToken ct) =>
            ValueTask.FromResult<string?>(null);

        public ValueTask<ListedItems> GetListedItemsAsync(
            string collection,
            ContentPath? folder,
            ContentSort? sort,
            int page,
            int pageSize,
            CancellationToken ct
        ) => ValueTask.FromResult(new ListedItems([], 0));

        public ValueTask<string?> GetLocalizedOverviewAddressAsync(
            string collection,
            string language,
            CancellationToken ct
        ) => ValueTask.FromResult<string?>(null);

        public ValueTask<ListedItems> GetLocalizedListedItemsAsync(
            string collection,
            string language,
            ContentPath? folder,
            ContentSort? sort,
            int page,
            int pageSize,
            CancellationToken ct
        ) => ValueTask.FromResult(new ListedItems([], 0));

        public ValueTask<IReadOnlyList<LanguageVersion>> GetLanguageVersionsAsync(
            string address,
            CancellationToken ct
        ) => ValueTask.FromResult<IReadOnlyList<LanguageVersion>>([]);

        public ValueTask<TermListing?> GetLocalizedTermItemsAsync(
            TermKind kind,
            string language,
            string slug,
            int page,
            int pageSize,
            CancellationToken ct
        ) => ValueTask.FromResult<TermListing?>(null);

        public ValueTask<IReadOnlyList<TermSummary>> GetLocalizedTermsAsync(
            TermKind kind,
            string language,
            CancellationToken ct
        ) => ValueTask.FromResult<IReadOnlyList<TermSummary>>([]);

        public ValueTask<AuthorListing?> GetAuthorItemsAsync(string id, int page, int pageSize, CancellationToken ct) =>
            ValueTask.FromResult<AuthorListing?>(null);

        public ValueTask<IReadOnlyList<AuthorSummary>> GetAuthorsAsync(CancellationToken ct) =>
            ValueTask.FromResult<IReadOnlyList<AuthorSummary>>([]);

        public ValueTask<AuthorListing?> GetLocalizedAuthorItemsAsync(
            string language,
            string id,
            int page,
            int pageSize,
            CancellationToken ct
        ) => ValueTask.FromResult<AuthorListing?>(null);

        public ValueTask<IReadOnlyList<AuthorSummary>> GetLocalizedAuthorsAsync(
            string language,
            CancellationToken ct
        ) => ValueTask.FromResult<IReadOnlyList<AuthorSummary>>([]);

        public ValueTask<PermalinkValidation> ValidatePermalinkAsync(
            ContentPath path,
            string permalink,
            CancellationToken ct
        ) => ValueTask.FromResult(validation ?? PermalinkValidation.Valid);

        public ValueTask<string?> GetProspectiveAddressAsync(
            ContentPath path,
            string? permalink,
            CancellationToken ct
        ) => ValueTask.FromResult<string?>(null);

        public ValueTask<IReadOnlyList<AddressCollision>> GetProspectiveCollisionsAsync(
            ContentPath path,
            string? permalink,
            CancellationToken ct
        ) => ValueTask.FromResult<IReadOnlyList<AddressCollision>>([]);

        public ValueTask<IReadOnlyList<UnmovedFile>> GetProspectiveUnmovedFilesAsync(
            ContentPath path,
            string? permalink,
            CancellationToken ct
        ) => ValueTask.FromResult<IReadOnlyList<UnmovedFile>>([]);

        public ValueTask<TermListing?> GetTermItemsAsync(
            TermKind kind,
            string slug,
            int page,
            int pageSize,
            CancellationToken ct
        ) => ValueTask.FromResult<TermListing?>(null);

        public ValueTask<IReadOnlyList<TermSummary>> GetTermsAsync(TermKind kind, CancellationToken ct) =>
            ValueTask.FromResult<IReadOnlyList<TermSummary>>([]);

        public ValueTask<IReadOnlyList<AliasRoute>> GetAliasesAsync(CancellationToken ct) =>
            ValueTask.FromResult<IReadOnlyList<AliasRoute>>([]);

        public ValueTask<ReEvaluation> ReEvaluateAsync(DateTimeOffset at, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new ReEvaluation([], null));

        public ValueTask RefreshAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }
}
