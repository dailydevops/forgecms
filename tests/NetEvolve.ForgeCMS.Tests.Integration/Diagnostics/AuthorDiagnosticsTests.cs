namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

/// <summary>The author diagnostics of the flat-file index name the file and carry the documented values (WP-214).</summary>
public class AuthorDiagnosticsTests
{
    private const string Config = """
        site:
          title: T
          baseUrl: https://example.org
        collections:
          - name: docs
            folder: docs
            urlPattern: /{path}
            defaultSlot: PageLayout
        """;

    private static IReadOnlyList<ContentDiagnosticEntry> All(FlatFileFixture fixture)
    {
        var index = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>();
        _ = fixture.Services.GetRequiredService<IAssetStore>();
        _ = fixture.Store.Rebuild();
        _ = index.Rebuild();
        return fixture.Services.GetRequiredService<IContentDiagnostics>().GetEntries();
    }

    private static string? Violation(ContentDiagnosticEntry entry)
    {
        var values = entry.Arguments.Values;
        _ = values.TryGetValue("kind", out var kind);
        var row = DiagnosticsDocTable.Rows().SingleOrDefault(r => r.Code == entry.Code && r.Kind == kind);
        if (row is null)
        {
            return $"{entry.Code}/{kind}: no documented row";
        }

        var missing = row.Arguments.Except(values.Keys).ToArray();
        var extra = values.Keys.Except(row.Arguments).Except(["kind"]).ToArray();
        return missing.Length + extra.Length == 0
            ? null
            : $"{entry.Code}/{kind}: missing [{string.Join(',', missing)}] extra [{string.Join(',', extra)}]";
    }

    private static IEnumerable<ContentDiagnosticEntry> Of(IReadOnlyList<ContentDiagnosticEntry> all, string code) =>
        all.Where(e => e.Code == code);

    [Test]
    public async Task EveryAuthorEntry_NamesTheFile_AndCarriesTheDocumentedArguments()
    {
        using var fixture = new FlatFileFixture(Config);
        var links = string.Join(
            ", ",
            Enumerable.Range(1, 12).Select(n => $"{{title: L{n}, url: 'https://example.org/{n}'}}")
        );
        fixture.Write(
            "authors/jane-doe.md",
            $"---\nname: Jane\nbio: [a]\navatar: 'https://evil.example/a.png'\nlinks: [{links}]\n---\nx\n"
        );
        fixture.Write("authors/Jane Doe.md", "---\nname: Second\n---\nx\n");
        fixture.Write("authors/noname.md", "---\nbio: x\n---\nx\n");
        fixture.Write("authors/big.md", $"---\nname: '{new string('n', 101)}'\n---\nx\n");
        fixture.Write("authors/deep/inner.md", "---\nname: Deep\n---\nx\n");
        fixture.Write("authors/linkshape.md", "---\nname: Shape\nlinks: 'https://example.org'\n---\nx\n");
        fixture.Write(
            "authors/badlinks.md",
            "---\nname: Links\nlinks:\n  - {title: Mail, url: 'mailto:jane@example.org'}\n  - {title: '', url: 'https://example.org'}\n---\nx\n"
        );
        fixture.Write("authors/broken.md", "---\nname: [unclosed\n---\nx\n");
        var many = string.Join(", ", Enumerable.Range(1, 12).Select(n => $"a{n}"));
        fixture.Write("docs/post.md", $"---\nauthors: ['jane-doe', 'ghost', 'Bad Id', 5, {many}]\n---\nx\n");
        fixture.Write("docs/other.md", "---\nauthors: {a: b}\n---\nx\n");
        fixture.Write("docs/authors/jane-doe.md", "---\ntitle: Real\n---\nx\n");

        var entries = All(fixture);

        string[] expected =
        [
            ContentDiagnosticCodes.AuthorAddressCollision,
            ContentDiagnosticCodes.AuthorLimitExceeded,
            ContentDiagnosticCodes.InvalidAuthor,
            ContentDiagnosticCodes.InvalidAuthorLink,
            ContentDiagnosticCodes.InvalidAuthorProfile,
            ContentDiagnosticCodes.UnknownAuthor,
            ContentDiagnosticCodes.InvalidFrontMatter,
        ];
        _ = await Assert.That(expected.Except(entries.Select(e => e.Code))).IsEmpty();
        var authorEntries = entries.Where(e => e.Code.Contains("Author", StringComparison.Ordinal)).ToList();
        _ = await Assert.That(authorEntries.Select(Violation).Where(v => v is not null)).IsEmpty();
        _ = await Assert.That(authorEntries.All(e => e.Severity == ContentDiagnosticSeverity.Warning)).IsTrue();

        var profile = Of(entries, ContentDiagnosticCodes.InvalidAuthorProfile).ToList();
        _ = await Assert
            .That(profile.Select(e => e.SourcePath).Distinct().Order())
            .IsEquivalentTo(["authors/big.md", "authors/deep/inner.md", "authors/jane-doe.md", "authors/noname.md"]);
        _ = await Assert
            .That(Of(entries, ContentDiagnosticCodes.UnknownAuthor).Select(e => e.Arguments.Values["id"]))
            .Contains("ghost");
        _ = await Assert
            .That(Of(entries, ContentDiagnosticCodes.AuthorAddressCollision).Select(e => e.SourcePath))
            .Contains("docs/authors/jane-doe.md");
        _ = await Assert
            .That(Of(entries, ContentDiagnosticCodes.InvalidFrontMatter).Select(e => e.SourcePath))
            .Contains("authors/broken.md");
        _ = await Assert
            .That(Of(entries, ContentDiagnosticCodes.InvalidAuthorLink).Select(e => e.SourcePath).Distinct().Order())
            .IsEquivalentTo(["authors/badlinks.md", "authors/jane-doe.md", "authors/linkshape.md"]);
    }

    [Test]
    public async Task Warnings_DisappearWhenTheFilesAreFixed()
    {
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("docs/a.md", "---\nauthors: [ghost]\n---\nx\n");
        _ = await Assert.That(Of(All(fixture), ContentDiagnosticCodes.UnknownAuthor).Count()).IsEqualTo(1);

        fixture.Write("authors/ghost.md", "---\nname: Ghost\n---\nx\n");
        var entries = All(fixture);

        _ = await Assert.That(Of(entries, ContentDiagnosticCodes.UnknownAuthor)).IsEmpty();
    }

    [Test]
    public async Task ASiteWithoutAnAuthorsFolder_ReportsNothingAboutAuthors()
    {
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("docs/a.md", "---\ntitle: A\n---\nx\n");

        var entries = All(fixture);

        _ = await Assert.That(entries.Where(e => e.Code.Contains("Author", StringComparison.Ordinal))).IsEmpty();
        _ = await Assert.That(entries.Where(e => e.Code == ContentDiagnosticCodes.MissingFolder)).IsEmpty();
    }
}
