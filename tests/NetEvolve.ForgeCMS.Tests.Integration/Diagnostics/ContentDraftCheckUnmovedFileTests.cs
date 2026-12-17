namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

/// <summary>
/// The draft check warns about a page-local file exactly when indexing reports <c>AssetNotMoved</c> for the same
/// content stored as files: each test stores the content in one site and reads the diagnostics of indexing, and runs
/// the draft check on the unsaved equivalent in another site.
/// </summary>
public class ContentDraftCheckUnmovedFileTests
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
        """;

    private static string Page(string? permalink = null, bool draft = false) =>
        "---\ntitle: T\n"
        + (permalink is null ? string.Empty : $"permalink: {permalink}\n")
        + (draft ? "draft: true\n" : string.Empty)
        + "---\nbody\n";

    private static readonly (string, string)[] Files =
    [
        ("docs/a/my pic.png", "binary"),
        ("docs/a/pic.png", "binary"),
        ("docs/a/q?.png", "binary"),
    ];

    // The names of the files for which indexing reports AssetNotMoved after the content is stored and rebuilt.
    private static string[] IndexingNames(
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
        return
        [
            .. fixture
                .Services.GetRequiredService<IContentDiagnostics>()
                .GetEntries()
                .Where(e => e.Code == ContentDiagnosticCodes.AssetNotMoved)
                .Select(e => e.SourcePath[(e.SourcePath.LastIndexOf('/', StringComparison.Ordinal) + 1)..])
                .Order(StringComparer.Ordinal),
        ];
    }

    // Runs the draft check on the unsaved equivalent: the other files are stored, the page is not (or as stored).
    private static async Task<IReadOnlyList<ContentDiagnosticEntry>> DraftCheck(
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
        return entries;
    }

    private static string[] WarnedNames(IEnumerable<ContentDiagnosticEntry> entries, IEnumerable<string> candidates) =>
        [
            .. candidates
                .Where(name =>
                    entries.Any(e =>
                        e.Code == ContentDiagnosticCodes.AssetNotMoved
                        && e.Message.StartsWith(
                            $"The page-local file '{ContentDiagnosticText.Clean(name)}' ",
                            StringComparison.Ordinal
                        )
                    )
                )
                .Order(StringComparer.Ordinal),
        ];

    private static readonly string[] AllNames = ["my pic.png", "pic.png", "q?.png"];

    [Test]
    [Arguments("/blog", null, 2)]
    [Arguments("/blog", "/blog", 2)]
    [Arguments("/blog/", "/blog", 2)]
    [Arguments("/blog", "/other", 2)]
    [Arguments(null, null, 0)]
    [Arguments("/bad path", null, 0)]
    [Arguments("/media/x", null, 0)]
    public async Task Warning_ExactlyWhenIndexingReportsAssetNotMoved(
        string? draftPermalink,
        string? storedPermalink,
        int expected,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var indexing = IndexingNames(Files, "docs/a/index.md", Page(storedPermalink ?? draftPermalink));
        // An invalid stored permalink is ignored by indexing: store the equivalent the draft would save.
        var viaDraftCheck = await DraftCheck(Files, "docs/a/index.md", Page(storedPermalink), draftPermalink, ct);

        // Indexing judges the stored state: for a changed permalink compare with the state the draft would save.
        var saved = IndexingNames(Files, "docs/a/index.md", Page(draftPermalink));
        _ = await Assert.That(saved.Length).IsEqualTo(expected);
        _ = await Assert.That(WarnedNames(viaDraftCheck, AllNames)).IsEquivalentTo(saved);
        if (storedPermalink == draftPermalink)
        {
            _ = await Assert.That(indexing).IsEquivalentTo(saved);
        }

        _ = await Assert
            .That(viaDraftCheck.Where(e => e.Code == ContentDiagnosticCodes.AssetNotMoved).Count())
            .IsEqualTo(expected);
    }

    [Test]
    public async Task Warning_IsAWarning_NamesFileAndReason_AndDoesNotBlock(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var entries = await DraftCheck(Files, "docs/a/index.md", Page(), "/blog", ct);

        var warnings = entries.Where(e => e.Code == ContentDiagnosticCodes.AssetNotMoved).ToList();
        _ = await Assert.That(warnings.Count).IsEqualTo(2);
        _ = await Assert.That(warnings.All(e => e.Severity == ContentDiagnosticSeverity.Warning)).IsTrue();
        _ = await Assert.That(warnings.All(e => e.SourcePath == "docs/a/index.md")).IsTrue();
        _ = await Assert.That(warnings.Any(e => e.Message.Contains("'my pic.png'", StringComparison.Ordinal))).IsTrue();
        _ = await Assert.That(entries.Any(e => e.Severity == ContentDiagnosticSeverity.Error)).IsFalse();
    }

    [Test]
    public async Task NoWarning_ForContestedPermalink_SinglePage_AndPageWithoutFiles(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        (string, string)[] contested = [.. Files, ("docs/b.md", Page("/blog"))];
        var viaDraftCheck = await DraftCheck(contested, "docs/a/index.md", Page(), "/blog", ct);

        _ = await Assert.That(viaDraftCheck.Any(e => e.Code == ContentDiagnosticCodes.AssetNotMoved)).IsFalse();
        _ = await Assert.That(IndexingNames(contested, "docs/a/index.md", Page("/blog"))).IsEmpty();

        // A single-file page has no page-local files; a folder page without files has nothing to move.
        (string, string)[] loose = [("docs/c/my pic.png", "binary"), ("docs/d/index.md", Page())];
        foreach (var page in new[] { "docs/c.md", "docs/d/index.md" })
        {
            var entries = await DraftCheck(loose, page, page == "docs/c.md" ? Page() : null, "/blog", ct);
            _ = await Assert.That(entries.Any(e => e.Code == ContentDiagnosticCodes.AssetNotMoved)).IsFalse();
        }

        _ = await Assert.That(IndexingNames(loose, "docs/c.md", Page("/blog"))).IsEmpty();
    }

    [Test]
    public async Task ErrorAndWarning_AppearTogether_WhenAFileCollidesAndAnotherCannotMove(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        (string, string)[] others = [.. Files, ("blog/pic.png.md", Page(draft: true))];

        var entries = await DraftCheck(others, "docs/a/index.md", Page(), "/blog", ct);

        _ = await Assert
            .That(entries.Where(e => e.Severity == ContentDiagnosticSeverity.Error).Select(e => e.Code))
            .IsEquivalentTo([ContentDiagnosticCodes.PermalinkCollision]);
        _ = await Assert.That(entries.Count(e => e.Code == ContentDiagnosticCodes.AssetNotMoved)).IsEqualTo(2);
        // Indexing reports the same unmovable files next to the collision.
        _ = await Assert.That(IndexingNames(others, "docs/a/index.md", Page("/blog")).Length).IsEqualTo(2);
    }

    [Test]
    public async Task HostileAndOverlongNames_AreCleaned(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var long1 = new string('x', 120) + " " + new string('y', 120) + ".png";
        (string, string)[] hostile =
        [
            ("docs/a/<b>x y<b>.png", "binary"),
            ("docs/a/ctl\u0007 \u202e.png", "binary"),
            ($"docs/a/{long1}", "binary"),
        ];

        var entries = await DraftCheck(hostile, "docs/a/index.md", Page(), "/" + new string('p', 2040), ct);

        var warnings = entries.Where(e => e.Code == ContentDiagnosticCodes.AssetNotMoved).ToList();
        _ = await Assert.That(warnings.Count).IsEqualTo(3);
        foreach (var warning in warnings)
        {
            _ = await Assert.That(warning.Message.Any(char.IsControl)).IsFalse();
            _ = await Assert.That(warning.Message.Contains('\u202e', StringComparison.Ordinal)).IsFalse();
            _ = await Assert.That(warning.Message.Length).IsLessThanOrEqualTo(ContentDiagnosticText.MaxLength);
        }
    }
}
