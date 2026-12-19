namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The static export writes one meta refresh page per alias (WP-212).</summary>
public class AliasExportTests
{
    private static List<object?> L(params string[] values) => [.. values];

    private static string Read(ExportHost host, string relative) =>
        File.ReadAllText(Path.Combine(host.Output, relative), Encoding.UTF8);

    [Test]
    public async Task Export_Alias_WritesAMetaRefreshPage_Snapshot(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        List<SeedPage> pages =
        [
            .. StandardSite.Pages(),
            new(
                "pages/team.md",
                "Team",
                "x",
                StandardSite.Meta(("permalink", "/a&b<c>'\"d/\u00fc"), ("aliases", L("/old", "/older/path/")))
            ),
            new("pages/docs/guide/index.md", "Guide", "x", StandardSite.Meta(("aliases", L("/guide")))),
        ];
        await using var host = await ExportHost.StartStandardAsync(pages: pages, cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(result.Exported).Contains("/old").And.Contains("/older/path").And.Contains("/guide");
        var files = new[] { "old/index.html", "older/path/index.html", "guide/index.html" };
        _ = await Verify(string.Join("\n", files.Select(f => $"=== {f}\n{Read(host, f)}")), "txt");
    }

    [Test]
    public async Task Export_AliasPage_HasNoScriptAndKeepsTheTargetInsideTheAttribute(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        List<SeedPage> pages =
        [
            new(
                "pages/team.md",
                "Team",
                "x",
                StandardSite.Meta(("permalink", "/x\"><script>alert(1)</script>"), ("aliases", L("/old")))
            ),
        ];
        await using var host = await ExportHost.StartStandardAsync(pages: pages, cancellationToken: ct);

        _ = await host.ExportAsync(cancellationToken: ct);

        var html = Read(host, "old/index.html");
        _ = await Assert.That(html).DoesNotContain("<script");
        _ = await Assert.That(html).Contains("content=\"0; url=/x%22%3E%3Cscript%3Ealert%281%29%3C/script%3E\"");
        _ = await Assert.That(html).Contains("<link rel=\"canonical\" href=\"https://example.test/x%22%3E%3Cscript%3E");
    }

    [Test]
    public async Task Export_AliasOfADraft_IsNotWrittenAndNotNamed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        List<SeedPage> pages =
        [
            .. StandardSite.Pages(),
            new("pages/wip.md", "WIP", "x", StandardSite.Meta(("draft", true), ("aliases", L("/old-secret")))),
        ];
        await using var host = await ExportHost.StartStandardAsync(pages: pages, cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(Directory.Exists(Path.Combine(host.Output, "old-secret"))).IsFalse();
        _ = await Assert
            .That(
                result
                    .Exported.Concat(result.Skipped)
                    .Concat(result.Failed)
                    .Any(e => e.Contains("old-secret", StringComparison.Ordinal))
            )
            .IsFalse();
        _ = await Assert.That(host.Warnings.Any(w => w.Contains("old-secret", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task Export_Alias_NeverOverwritesAnExportedPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            pages: [new SeedPage("pages/about.md", "About us", "real page")],
            configureServices: (s, parts) =>
            {
                var wrapped = new AliasInjectingIndex(parts.Index, "/about", "/elsewhere");
                _ = s.AddSingleton<IContentRouteIndex>(wrapped);
            },
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(Read(host, "about/index.html")).Contains("About us");
        _ = await Assert.That(Read(host, "about/index.html")).DoesNotContain("Redirecting");
        _ = await Assert.That(result.Skipped).Contains("/about");
        _ = await Assert.That(host.Warnings.Any(w => w.Contains("already written", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Export_AliasThatTheSiteNoLongerRedirects_IsSkipped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            configureServices: (s, parts) =>
                s.AddSingleton<IContentRouteIndex>(new AliasInjectingIndex(parts.Index, "/ghost", "/about", false)),
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Skipped).Contains("/ghost");
        _ = await Assert.That(Directory.Exists(Path.Combine(host.Output, "ghost"))).IsFalse();
    }

    /// <summary>Lists one alias that the wrapped index does not know; it resolves to a redirect once the aliases were asked for.</summary>
    private sealed class AliasInjectingIndex(
        IContentRouteIndex inner,
        string alias,
        string target,
        bool redirects = true
    ) : IContentRouteIndex
    {
        private volatile bool _listed;

        public ValueTask<RouteResolution> ResolveAsync(string requestPath, CancellationToken ct) =>
            _listed && redirects && requestPath == alias
                ? ValueTask.FromResult<RouteResolution>(new RouteRedirect(target, false))
                : inner.ResolveAsync(requestPath, ct);

        public ValueTask<ReEvaluation> ReEvaluateAsync(DateTimeOffset at, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return inner.ReEvaluateAsync(at, cancellationToken);
        }

        public ValueTask RefreshAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return inner.RefreshAsync(cancellationToken);
        }

        public ValueTask<IReadOnlyList<AliasRoute>> GetAliasesAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            _listed = true;
            return ValueTask.FromResult<IReadOnlyList<AliasRoute>>([new AliasRoute(alias, target, false)]);
        }

        public ValueTask<TermListing?> GetTermItemsAsync(
            TermKind kind,
            string slug,
            int page,
            int pageSize,
            CancellationToken ct
        ) => inner.GetTermItemsAsync(kind, slug, page, pageSize, ct);

        public ValueTask<IReadOnlyList<TermSummary>> GetTermsAsync(TermKind kind, CancellationToken ct) =>
            inner.GetTermsAsync(kind, ct);

        public ValueTask<ContentAddress?> GetAddressAsync(ContentPath path, CancellationToken ct) =>
            inner.GetAddressAsync(path, ct);

        public ValueTask<string?> GetOverviewAddressAsync(string collection, CancellationToken ct) =>
            inner.GetOverviewAddressAsync(collection, ct);

        public ValueTask<ListedItems> GetListedItemsAsync(
            string collection,
            ContentPath? folder,
            ContentSort? sort,
            int page,
            int pageSize,
            CancellationToken ct
        ) => inner.GetListedItemsAsync(collection, folder, sort, page, pageSize, ct);

        public ValueTask<string?> GetLocalizedOverviewAddressAsync(
            string collection,
            string language,
            CancellationToken ct
        ) => inner.GetLocalizedOverviewAddressAsync(collection, language, ct);

        public ValueTask<ListedItems> GetLocalizedListedItemsAsync(
            string collection,
            string language,
            ContentPath? folder,
            ContentSort? sort,
            int page,
            int pageSize,
            CancellationToken ct
        ) => inner.GetLocalizedListedItemsAsync(collection, language, folder, sort, page, pageSize, ct);

        public ValueTask<IReadOnlyList<LanguageVersion>> GetLanguageVersionsAsync(
            string address,
            CancellationToken ct
        ) => inner.GetLanguageVersionsAsync(address, ct);

        public ValueTask<TermListing?> GetLocalizedTermItemsAsync(
            TermKind kind,
            string language,
            string slug,
            int page,
            int pageSize,
            CancellationToken ct
        ) => inner.GetLocalizedTermItemsAsync(kind, language, slug, page, pageSize, ct);

        public ValueTask<IReadOnlyList<TermSummary>> GetLocalizedTermsAsync(
            TermKind kind,
            string language,
            CancellationToken ct
        ) => inner.GetLocalizedTermsAsync(kind, language, ct);

        public ValueTask<AuthorListing?> GetAuthorItemsAsync(string id, int page, int pageSize, CancellationToken ct) =>
            inner.GetAuthorItemsAsync(id, page, pageSize, ct);

        public ValueTask<IReadOnlyList<AuthorSummary>> GetAuthorsAsync(CancellationToken ct) =>
            inner.GetAuthorsAsync(ct);

        public ValueTask<AuthorListing?> GetLocalizedAuthorItemsAsync(
            string language,
            string id,
            int page,
            int pageSize,
            CancellationToken ct
        ) => inner.GetLocalizedAuthorItemsAsync(language, id, page, pageSize, ct);

        public ValueTask<IReadOnlyList<AuthorSummary>> GetLocalizedAuthorsAsync(
            string language,
            CancellationToken ct
        ) => inner.GetLocalizedAuthorsAsync(language, ct);

        public ValueTask<PermalinkValidation> ValidatePermalinkAsync(
            ContentPath path,
            string permalink,
            CancellationToken ct
        ) => inner.ValidatePermalinkAsync(path, permalink, ct);

        public ValueTask<string?> GetProspectiveAddressAsync(
            ContentPath path,
            string? permalink,
            CancellationToken ct
        ) => inner.GetProspectiveAddressAsync(path, permalink, ct);

        public ValueTask<IReadOnlyList<AddressCollision>> GetProspectiveCollisionsAsync(
            ContentPath path,
            string? permalink,
            CancellationToken ct
        ) => inner.GetProspectiveCollisionsAsync(path, permalink, ct);

        public ValueTask<IReadOnlyList<UnmovedFile>> GetProspectiveUnmovedFilesAsync(
            ContentPath path,
            string? permalink,
            CancellationToken ct
        ) => inner.GetProspectiveUnmovedFilesAsync(path, permalink, ct);
    }
}
