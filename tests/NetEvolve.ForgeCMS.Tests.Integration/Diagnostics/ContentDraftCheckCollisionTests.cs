namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

/// <summary>
/// The draft check blocks exactly when indexing reports a collision for the same content stored as files: each test
/// stores the content in one site and reads the diagnostics of indexing, and runs the draft check on the unsaved
/// equivalent in another site.
/// </summary>
public class ContentDraftCheckCollisionTests
{
    private const string Config = """
        site:
          title: Test Site
          baseUrl: https://example.org
        collections:
          - name: docs
            folder: docs
            urlPattern: /docs/{path}
            defaultSlot: PageLayout
          - name: blog
            folder: blog
            urlPattern: /blog/{slug}
            defaultSlot: PostLayout
          - name: extra
            folder: extra
            urlPattern: /docs/{slug}
            defaultSlot: PageLayout
        """;

    private static readonly string[] CollisionCodes =
    [
        ContentDiagnosticCodes.PermalinkCollision,
        ContentDiagnosticCodes.DuplicateRoute,
    ];

    private static string Page(string? permalink = null, bool draft = false) =>
        "---\ntitle: T\n"
        + (permalink is null ? string.Empty : $"permalink: {permalink}\n")
        + (draft ? "draft: true\n" : string.Empty)
        + "---\nbody\n";

    // Stores the files and the page as files, rebuilds, and tells whether indexing reports a collision for the page.
    private static bool IndexingReportsACollision(
        IEnumerable<(string Path, string Text)> others,
        string pagePath,
        string pageText
    )
    {
        using var fixture = new FlatFileFixture(Config);
        foreach (var (path, text) in others)
        {
            fixture.Write(path, text);
        }

        fixture.Write(pagePath, pageText);
        var index = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>();
        _ = fixture.Store.Rebuild();
        _ = index.Rebuild();
        return fixture
            .Services.GetRequiredService<IContentDiagnostics>()
            .GetEntries()
            .Any(e => CollisionCodes.Contains(e.Code));
    }

    // Runs the draft check on the unsaved equivalent: the other files are stored, the page is not (or without the permalink).
    private static async Task<bool> DraftCheckBlocks(
        IEnumerable<(string Path, string Text)> others,
        string pagePath,
        string? storedPageText,
        string? permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(Config);
        foreach (var (path, text) in others)
        {
            fixture.Write(path, text);
        }

        if (storedPageText is not null)
        {
            fixture.Write(pagePath, storedPageText);
        }

        _ = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>();
        var diagnostics = fixture.Services.GetRequiredService<IContentDiagnostics>();
        var before = diagnostics.GetEntries().Count;
        var entries = await fixture
            .Services.GetRequiredService<IContentDraftCheck>()
            .CheckAsync(new ContentPath(pagePath), "body", permalink, ct);

        _ = await Assert.That(diagnostics.GetEntries().Count).IsEqualTo(before);
        return entries.Any(e => e.Severity == ContentDiagnosticSeverity.Error && CollisionCodes.Contains(e.Code));
    }

    [Test]
    [Arguments("blog/pic.png.md", true)]
    [Arguments("blog/other.md", false)]
    public async Task MovedPageLocalFile_BlocksExactlyWhenIndexingReportsACollision(
        string otherPage,
        bool collides,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        (string, string)[] others = [("docs/a/pic.png", "binary"), (otherPage, Page(draft: true))];

        var indexing = IndexingReportsACollision(others, "docs/a/index.md", Page("/blog"));
        var viaDraftCheck = await DraftCheckBlocks(others, "docs/a/index.md", Page(), "/blog", ct);

        _ = await Assert.That(indexing).IsEqualTo(collides);
        _ = await Assert.That(viaDraftCheck).IsEqualTo(indexing);
    }

    [Test]
    [Arguments("extra/my page.md", true)]
    [Arguments("extra/other page.md", false)]
    public async Task DerivedAddressThatIsNotAValidPermalink_BlocksExactlyWhenIndexingReportsACollision(
        string otherPage,
        bool collides,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        // Drafts, so that no overview of /docs is claimed twice.
        (string, string)[] others = [(otherPage, Page(draft: true))];

        var indexing = IndexingReportsACollision(others, "docs/my page.md", Page(draft: true));
        var viaDraftCheck = await DraftCheckBlocks(others, "docs/my page.md", null, null, ct);

        _ = await Assert.That(indexing).IsEqualTo(collides);
        _ = await Assert.That(viaDraftCheck).IsEqualTo(indexing);
    }
}
