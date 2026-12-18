namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

/// <summary>The four term diagnostics of the flat-file index name the file (WP-208).</summary>
public class TermDiagnosticsTests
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

    private static IReadOnlyList<ContentDiagnosticEntry> Entries(FlatFileFixture fixture, string code)
    {
        _ = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>();
        _ = fixture.Services.GetRequiredService<IAssetStore>();
        _ = fixture.Store;
        return
        [
            .. fixture
                .Services.GetRequiredService<IContentDiagnostics>()
                .GetEntries()
                .Where(e => e.Code == code)
                .OrderBy(e => e.SourcePath, StringComparer.Ordinal),
        ];
    }

    [Test]
    public async Task InvalidTerm_NamesTheFile_AndTheSiteStarts()
    {
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("docs/a.md", "---\ntags: ['ok', '!!!', 5]\ncategories: {a: b}\n---\nx\n");
        fixture.Write("docs/b.md", "---\ntags: fine\n---\nx\n");

        var entries = Entries(fixture, ContentDiagnosticCodes.InvalidTerm);

        _ = await Assert.That(entries.Select(e => e.SourcePath).Distinct()).IsEquivalentTo(["docs/a.md"]);
        _ = await Assert.That(entries.Count).IsEqualTo(3);
        _ = await Assert.That(entries.All(e => e.Severity == ContentDiagnosticSeverity.Warning)).IsTrue();
        _ = await Assert.That(entries.Any(e => e.Message.Contains("'!!!'", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task TermSpellingCollision_NamesBothFilesAndSpellings_ButNotACaseOnlyDifference()
    {
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("docs/a.md", "---\ntags: ['C#', 'DotNet']\n---\nx\n");
        fixture.Write("docs/b.md", "---\ntags: ['C', 'dotnet']\n---\nx\n");

        var entries = Entries(fixture, ContentDiagnosticCodes.TermSpellingCollision);

        _ = await Assert.That(entries.Select(e => e.SourcePath)).IsEquivalentTo(["docs/a.md", "docs/b.md"]);
        _ = await Assert
            .That(entries[0].Message)
            .Contains("'C#'")
            .And.Contains("'C'")
            .And.Contains("docs/a.md")
            .And.Contains("docs/b.md");
    }

    [Test]
    public async Task TermLimitExceeded_NamesTheFile()
    {
        using var fixture = new FlatFileFixture(Config);
        var many = string.Join(", ", Enumerable.Range(1, 60).Select(n => $"'t{n}'"));
        fixture.Write("docs/a.md", $"---\ntags: [{many}]\n---\nx\n");

        var entries = Entries(fixture, ContentDiagnosticCodes.TermLimitExceeded);

        _ = await Assert.That(entries.Select(e => e.SourcePath)).IsEquivalentTo(["docs/a.md"]);
    }

    [Test]
    public async Task TermAddressCollision_NamesTheFileOfTheRealContent()
    {
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("docs/tags/dotnet.md", "---\ntitle: Real\n---\nx\n");
        fixture.Write("docs/post.md", "---\ntags: [dotnet, web]\n---\nx\n");

        var entries = Entries(fixture, ContentDiagnosticCodes.TermAddressCollision);

        _ = await Assert.That(entries.Select(e => e.SourcePath)).Contains("docs/tags/dotnet.md");
        _ = await Assert
            .That(entries.Any(e => e.Message.Contains("'/tags/dotnet/'", StringComparison.Ordinal)))
            .IsTrue();
        _ = await Assert.That(entries.Any(e => e.Message.Contains("web", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task TermAddressCollision_OfTheOverview_IsReported()
    {
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("docs/tags/index.md", "---\ntitle: Real\n---\nx\n");
        fixture.Write("docs/post.md", "---\ntags: [web]\n---\nx\n");

        var entries = Entries(fixture, ContentDiagnosticCodes.TermAddressCollision);

        _ = await Assert.That(entries.Select(e => e.SourcePath)).IsEquivalentTo(["docs/tags/index.md"]);
    }

    [Test]
    public async Task Warnings_DisappearWhenTheFileIsFixed()
    {
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("docs/a.md", "---\ntags: ['!!!']\n---\nx\n");
        _ = Entries(fixture, ContentDiagnosticCodes.InvalidTerm);

        fixture.Write("docs/a.md", "---\ntags: [ok]\n---\nx\n");
        _ = fixture.Store.Rebuild();
        _ = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>().Rebuild();

        _ = await Assert.That(Entries(fixture, ContentDiagnosticCodes.InvalidTerm)).IsEmpty();
    }

    [Test]
    public async Task Rebuild_FollowsTheChangedFiles(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("docs/a.md", "---\ntags: [one]\n---\nx\n");
        var index = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>();
        _ = await Assert
            .That(
                await index.GetTermItemsAsync(NetEvolve.ForgeCMS.Abstractions.Templates.TermKind.Tag, "one", 1, 10, ct)
            )
            .IsNotNull();

        fixture.Write("docs/a.md", "---\ntags: [two]\ndraft: false\n---\nx\n");
        _ = fixture.Store.Rebuild();
        _ = index.Rebuild();

        _ = await Assert
            .That(
                await index.GetTermItemsAsync(NetEvolve.ForgeCMS.Abstractions.Templates.TermKind.Tag, "one", 1, 10, ct)
            )
            .IsNull();
        _ = await Assert
            .That(
                await index.GetTermItemsAsync(NetEvolve.ForgeCMS.Abstractions.Templates.TermKind.Tag, "two", 1, 10, ct)
            )
            .IsNotNull();
    }
}
