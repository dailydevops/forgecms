namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Routing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class FlatFileContentRouteIndexTests
{
    private static IContentRouteIndex Index(FlatFileFixture fixture) =>
        fixture.Services.GetRequiredService<IContentRouteIndex>();

    [Test]
    public async Task Registration_ResolvesTheFlatFileIndex_AsSingleton()
    {
        using var fixture = new FlatFileFixture();

        _ = await Assert.That(Index(fixture)).IsTypeOf<FlatFileContentRouteIndex>();
        _ = await Assert.That(Index(fixture)).IsSameReferenceAs(Index(fixture));
    }

    [Test]
    public async Task Resolve_PageId_EqualsTheIdOfTheStoreItem(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "---\ntitle: A\n---\nbody");
        fixture.Write("docs/b.md", "---\nid: 11111111-2222-3333-4444-555555555555\n---\n");

        foreach (var (route, path) in new[] { ("/docs/a", "docs/a.md"), ("/docs/b", "docs/b.md") })
        {
            var resolved = (PageRoute)await Index(fixture).ResolveAsync(route, cancellationToken);
            var item = await fixture.Store.GetAsync(new ContentPath(path), cancellationToken);

            _ = await Assert.That(resolved.Id).IsEqualTo(item!.Id);
            _ = await Assert.That(resolved.Path).IsEqualTo(item.Path);
        }
    }

    [Test]
    public async Task Resolve_OverviewFolder_CanBeQueriedThroughTheStore(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/guide/_index.md", "---\ntitle: Guide\n---\n");
        fixture.Write("docs/guide/a.md", "---\ntitle: A\n---\n");
        fixture.Write("docs/guide/sub/index.md", "---\ntitle: Sub\n---\n");
        fixture.Write("docs/other.md", "---\ntitle: O\n---\n");

        var overview = (SectionOverviewRoute)await Index(fixture).ResolveAsync("/docs/guide/", cancellationToken);
        var items = await fixture.Store.QueryAsync(
            new ContentQuery(overview.Collection, 10, Folder: overview.Folder),
            cancellationToken
        );

        _ = await Assert
            .That(items.Items.Select(i => i.Title).Order(StringComparer.Ordinal))
            .IsEquivalentTo(["A", "Sub"]);
    }

    [Test]
    public async Task Resolve_CollisionBetweenCollections_WarnsOnceNamingRouteAndFiles(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(
            """
            site:
              title: T
              baseUrl: https://example.org
            collections:
              - name: one
                folder: one
                urlPattern: /x/{path}
                defaultSlot: PageLayout
              - name: two
                folder: two
                urlPattern: /x/{path}
                defaultSlot: PageLayout
            """
        );
        fixture.Write("one/a.md", "");
        fixture.Write("two/a.md", "");
        fixture.Write("two/b.md", "");

        var index = Index(fixture);

        _ = await Assert.That(await index.ResolveAsync("/x/a", cancellationToken)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/x/b", cancellationToken)).IsTypeOf<PageRoute>();
        var warnings = fixture
            .Warnings.Where(w => w.Contains("Route '/x/a' is claimed by several collections", StringComparison.Ordinal))
            .ToList();
        _ = await Assert.That(warnings).HasSingleItem();
        _ = await Assert.That(warnings[0]).Contains("/x/a").And.Contains("one/a.md").And.Contains("two/a.md");
    }

    [Test]
    public async Task Permalink_Collision_WarnsOnceNamingEveryFile(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "---\npermalink: /same\n---\n");
        fixture.Write("blog/b.md", "---\npermalink: /same\n---\n");
        fixture.Write("docs/c.md", "---\npermalink: /docs/d\n---\n");
        fixture.Write("docs/d.md", "");

        var index = Index(fixture);

        _ = await Assert.That(await index.ResolveAsync("/same", cancellationToken)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/docs/d", cancellationToken)).IsTypeOf<RouteNotFound>();
        var warnings = fixture.Warnings.Where(w => w.Contains("Permalink '", StringComparison.Ordinal)).ToList();
        _ = await Assert.That(warnings.Count).IsEqualTo(2);
        var same = warnings.Single(w => w.Contains("'/same'", StringComparison.Ordinal));
        _ = await Assert.That(same).Contains("docs/a.md").And.Contains("blog/b.md");
        var other = warnings.Single(w => w.Contains("'/docs/d'", StringComparison.Ordinal));
        _ = await Assert.That(other).Contains("docs/c.md").And.Contains("docs/d.md");
    }

    [Test]
    public async Task PermalinkFiles_Collision_WarnsOnceNamingEveryFile(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/team/index.md", "---\npermalink: /crew\n---\n");
        fixture.Write("docs/team/photo.png", "x");
        fixture.Write("docs/note.md", "---\npermalink: /crew/photo.png\n---\n");

        var index = Index(fixture);

        _ = await Assert.That(await index.ResolveAsync("/crew/photo.png", cancellationToken)).IsTypeOf<RouteNotFound>();
        var warnings = fixture.Warnings.Where(w => w.Contains("'/crew/photo.png'", StringComparison.Ordinal)).ToList();
        _ = await Assert.That(warnings.Count).IsEqualTo(1);
        _ = await Assert.That(warnings[0]).Contains("docs/team/photo.png").And.Contains("docs/note.md");
    }

    [Test]
    public async Task PermalinkFiles_UnmovableFile_WarnsOnceNamingTheFile(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/team/index.md", "---\npermalink: /crew\n---\n");
        fixture.Write("docs/team/my photo.png", "x");

        var index = Index(fixture);

        _ = await Assert
            .That(await index.ResolveAsync("/crew/my photo.png", cancellationToken))
            .IsTypeOf<RouteNotFound>();
        _ = await Assert
            .That(await index.ResolveAsync("/docs/team/my photo.png", cancellationToken))
            .IsTypeOf<RouteNotFound>();
        var warnings = fixture.Warnings.Where(w => w.Contains("does not follow", StringComparison.Ordinal)).ToList();
        _ = await Assert.That(warnings.Count).IsEqualTo(1);
        _ = await Assert.That(warnings[0]).Contains("docs/team/my photo.png").And.Contains("'/crew'");
    }

    [Test]
    public async Task Permalink_Invalid_WarnsOnceWithFileAndValue(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "---\npermalink: //evil.example/x\n---\n");

        var index = Index(fixture);

        _ = await Assert.That(await index.ResolveAsync("/docs/a", cancellationToken)).IsTypeOf<PageRoute>();
        _ = await fixture.Store.GetAsync(new ContentPath("docs/a.md"), cancellationToken);
        var warnings = fixture.Warnings.Where(w => w.Contains("InvalidPermalink", StringComparison.Ordinal)).ToList();
        _ = await Assert.That(warnings.Count).IsGreaterThanOrEqualTo(1);
        _ = await Assert.That(warnings[0]).Contains("docs/a.md").And.Contains("//evil.example/x");
    }

    [Test]
    public async Task Resolve_BrokenFrontMatterAndSymbolicLinks_AreNotServedAndDoNotCrash(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/broken.md", "---\ndate: yesterday\n---\n");
        fixture.Write("docs/ok/index.md", "");
        fixture.Write("outside/secret.png", "x");
        var linked = FlatFileFixture.TryLink(
            Path.Combine(fixture.Root, "docs", "ok", "secret.png"),
            Path.Combine(fixture.Root, "outside", "secret.png"),
            directory: false
        );

        var index = Index(fixture);

        _ = await Assert.That(await index.ResolveAsync("/docs/broken", cancellationToken)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/docs/ok/", cancellationToken)).IsTypeOf<PageRoute>();
        if (linked)
        {
            _ = await Assert
                .That(await index.ResolveAsync("/docs/ok/secret.png", cancellationToken))
                .IsTypeOf<RouteNotFound>();
        }
    }

    [Test]
    public async Task Resolve_MissingCollectionFolder_ServesNothingFromIt(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "");

        var index = Index(fixture);

        _ = await Assert.That(await index.ResolveAsync("/docs/a", cancellationToken)).IsTypeOf<PageRoute>();
        _ = await Assert.That(await index.ResolveAsync("/blog/x", cancellationToken)).IsTypeOf<RouteNotFound>();
    }

    [Test]
    public async Task Resolve_CancelledToken_ThrowsButNullPathAlwaysThrowsArgumentNull()
    {
        using var fixture = new FlatFileFixture();
        var index = Index(fixture);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await index.ResolveAsync("/", cts.Token))
            .Throws<OperationCanceledException>();
        _ = await Assert.That(async () => await index.ResolveAsync(null!, default)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Rebuild_PicksUpChanges_AndAFailedRebuildKeepsTheOldTable(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "");
        var provider = new SwitchableConfiguration(
            ((ISiteConfigurationProvider)fixture.Services.GetRequiredService<ISiteConfigurationProvider>()).Current
        );
        var index = new FlatFileContentRouteIndex(
            new PathGuard(fixture.Root),
            provider,
            Options.Create(new FlatFileOptions()),
            NullLogger<FlatFileContentRouteIndex>.Instance
        );
        fixture.Write("docs/b.md", "");

        var applied = index.Rebuild();
        provider.Broken = true;
        var failed = index.Rebuild();

        _ = await Assert.That(applied).IsTrue();
        _ = await Assert.That(failed).IsFalse();
        _ = await Assert.That(await index.ResolveAsync("/docs/b", cancellationToken)).IsTypeOf<PageRoute>();
    }

    [Test]
    public async Task Constructor_NullArguments_Throw()
    {
        using var fixture = new FlatFileFixture();
        var guard = new PathGuard(fixture.Root);
        var config = fixture.Services.GetRequiredService<ISiteConfigurationProvider>();
        var options = Options.Create(new FlatFileOptions());
        var logger = NullLogger<FlatFileContentRouteIndex>.Instance;

        _ = await Assert
            .That(() => new FlatFileContentRouteIndex(null!, config, options, logger))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(() => new FlatFileContentRouteIndex(guard, null!, options, logger))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(() => new FlatFileContentRouteIndex(guard, config, null!, logger))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(() => new FlatFileContentRouteIndex(guard, config, options, null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Localized_SiteLanguage_EqualsTheMembersWithoutLanguage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/_index.md", "---\ntitle: Docs\n---\n");
        fixture.Write("docs/a.md", "---\ntitle: A\n---\n");
        fixture.Write("blog/p.md", "---\ntitle: P\ntags: [x]\n---\n");
        var index = Index(fixture);
        var language = fixture.Services.GetRequiredService<ISiteConfigurationProvider>().Current.Language;

        _ = await Assert
            .That(await index.GetLocalizedOverviewAddressAsync("docs", language, cancellationToken))
            .IsEqualTo(await index.GetOverviewAddressAsync("docs", cancellationToken));
        var plain = await index.GetListedItemsAsync("docs", null, null, 1, 10, cancellationToken);
        var localized = await index.GetLocalizedListedItemsAsync(
            "docs",
            language,
            null,
            null,
            1,
            10,
            cancellationToken
        );
        _ = await Assert.That(localized.TotalCount).IsEqualTo(plain.TotalCount);
        _ = await Assert.That(localized.Paths).IsEquivalentTo(plain.Paths);
        _ = await Assert.That(plain.TotalCount).IsGreaterThan(0);
        var terms = await index.GetTermsAsync(TermKind.Tag, cancellationToken);
        _ = await Assert
            .That(await index.GetLocalizedTermsAsync(TermKind.Tag, language, cancellationToken))
            .IsEquivalentTo(terms);
        _ = await Assert.That(terms).IsNotEmpty();
        var listing = await index.GetLocalizedTermItemsAsync(TermKind.Tag, language, "x", 1, 10, cancellationToken);
        _ = await Assert.That(listing).IsNotNull();
        _ = await Assert.That(listing!.Items.TotalCount).IsEqualTo(1);
    }

    [Test]
    public async Task Localized_OtherLanguage_IsEmpty(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/_index.md", "---\ntitle: Docs\n---\n");
        fixture.Write("blog/p.md", "---\ntitle: P\ntags: [x]\n---\n");
        var index = Index(fixture);

        _ = await Assert.That(await index.GetLocalizedOverviewAddressAsync("docs", "xx", cancellationToken)).IsNull();
        var listed = await index.GetLocalizedListedItemsAsync("docs", "xx", null, null, 1, 10, cancellationToken);
        _ = await Assert.That(listed.TotalCount).IsEqualTo(0);
        _ = await Assert.That(listed.Paths).IsEmpty();
        _ = await Assert
            .That(await index.GetLocalizedTermItemsAsync(TermKind.Tag, "xx", "x", 1, 10, cancellationToken))
            .IsNull();
        _ = await Assert.That(await index.GetLocalizedTermsAsync(TermKind.Tag, "xx", cancellationToken)).IsEmpty();
    }

    [Test]
    public async Task Localized_InvalidArguments_Throw(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var index = Index(fixture);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await index.GetLocalizedOverviewAddressAsync("docs", "en", cts.Token))
            .Throws<OperationCanceledException>();
        _ = await Assert
            .That(async () => await index.GetLocalizedOverviewAddressAsync("docs", null!, default))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(async () => await index.GetLocalizedListedItemsAsync("docs", null!, null, null, 1, 10, default))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(async () => await index.GetLocalizedListedItemsAsync(null!, "xx", null, null, 1, 10, default))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(async () => await index.GetLocalizedListedItemsAsync("docs", "xx", null, null, 0, 10, default))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () => await index.GetLocalizedListedItemsAsync("docs", "xx", null, null, 1, 0, default))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () =>
                await index.GetLocalizedListedItemsAsync(
                    "docs",
                    "xx",
                    null,
                    null,
                    1,
                    CollectionDefinition.MaxPageSize + 1,
                    default
                )
            )
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () => await index.GetLocalizedTermItemsAsync(TermKind.Tag, null!, "x", 1, 10, default))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(async () => await index.GetLocalizedTermItemsAsync(TermKind.Tag, "xx", null!, 1, 10, default))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(async () => await index.GetLocalizedTermItemsAsync(TermKind.Tag, "xx", "x", 0, 10, default))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () => await index.GetLocalizedTermItemsAsync(TermKind.Tag, "xx", "x", 1, 0, default))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () =>
                await index.GetLocalizedTermItemsAsync(
                    TermKind.Tag,
                    "xx",
                    "x",
                    1,
                    CollectionDefinition.MaxPageSize + 1,
                    default
                )
            )
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () => await index.GetLocalizedTermsAsync(TermKind.Tag, null!, default))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(async () => await index.GetLanguageVersionsAsync(null!, default))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(async () => await index.GetLanguageVersionsAsync("/docs/a", cts.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task GetLanguageVersions_ReturnsTheSingleVersionOfAPage_AndNothingElse(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "---\ntitle: A\n---\n");
        fixture.Write("docs/_index.md", "---\ntitle: Docs\n---\n");
        var index = Index(fixture);
        var language = fixture.Services.GetRequiredService<ISiteConfigurationProvider>().Current.Language;

        var versions = await index.GetLanguageVersionsAsync("/docs/a", cancellationToken);

        _ = await Assert.That(versions).HasSingleItem();
        _ = await Assert.That(versions[0]).IsEqualTo(new LanguageVersion(language, "/docs/a", false));
        _ = await Assert.That(await index.GetLanguageVersionsAsync("/docs/", cancellationToken)).IsEmpty();
        _ = await Assert.That(await index.GetLanguageVersionsAsync("/nowhere", cancellationToken)).IsEmpty();
    }

    private sealed class SwitchableConfiguration(SiteConfiguration current) : ISiteConfigurationProvider
    {
        public bool Broken { get; set; }

        public SiteConfiguration Current => Broken ? throw new InvalidOperationException("broken") : current;
    }
}
