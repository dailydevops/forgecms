namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class AliasDiagnosticsTests
{
    private const string OneCollection = """
        site:
          title: T
          baseUrl: https://example.org
        collections:
          - name: docs
            folder: docs
            urlPattern: /docs/{path}
            defaultSlot: PageLayout
        """;

    private static IContentDiagnostics Diagnostics(FlatFileFixture fixture)
    {
        _ = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>();
        _ = fixture.Services.GetRequiredService<IAssetStore>();
        _ = fixture.Store;
        return fixture.Services.GetRequiredService<IContentDiagnostics>();
    }

    private static List<ContentDiagnosticEntry> Of(FlatFileFixture fixture, string code) =>
        [.. Diagnostics(fixture).GetEntries().Where(e => e.Code == code)];

    [Test]
    public async Task InvalidAlias_YieldsOneWarningNamingFileAndValue_PageStaysReachable()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/a.md", "---\ntitle: A\naliases:\n  - /good\n  - '//evil.example/x'\n---\nbody\n");

        var entries = Of(fixture, ContentDiagnosticCodes.InvalidAlias);

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].SourcePath).IsEqualTo("docs/a.md");
        _ = await Assert.That(entries[0].Severity).IsEqualTo(ContentDiagnosticSeverity.Warning);
        _ = await Assert.That(entries[0].Message).Contains("//evil.example/x");
    }

    [Test]
    public async Task InvalidAlias_WrongType_YieldsAWarning()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/a.md", "---\naliases: 42\n---\n");
        fixture.Write("docs/b.md", "---\naliases:\n  a: /x\n---\n");

        var entries = Of(fixture, ContentDiagnosticCodes.InvalidAlias);

        _ = await Assert
            .That(entries.Select(e => e.SourcePath).Order(StringComparer.Ordinal))
            .IsEquivalentTo(["docs/a.md", "docs/b.md"]);
    }

    [Test]
    public async Task InvalidAlias_BelowAHostReservedPrefix_IsReported()
    {
        using var fixture = new FlatFileFixture(OneCollection)
        {
            Reserved = new NetEvolve.ForgeCMS.Abstractions.Routing.ReservedPrefixSet(["/api"]),
        };
        fixture.Write("docs/a.md", "---\naliases: /api/old\n---\n");

        var entries = Of(fixture, ContentDiagnosticCodes.InvalidAlias);

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Message).Contains("/api/old").And.Contains("reserved");
    }

    [Test]
    public async Task InvalidAlias_MoreThan32_IsReportedOnce()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        var list = string.Concat(Enumerable.Range(1, 40).Select(n => $"  - /old-{n}\n"));
        fixture.Write("docs/a.md", $"---\naliases:\n{list}---\n");

        var entries = Of(fixture, ContentDiagnosticCodes.InvalidAlias);

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].SourcePath).IsEqualTo("docs/a.md");
    }

    [Test]
    public async Task AliasCollision_WithAPage_NamesFileAndValue_AndThePageWins()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/a.md", "---\naliases: /docs/b\n---\n");
        fixture.Write("docs/b.md", "---\ntitle: B\n---\n");

        var entries = Of(fixture, ContentDiagnosticCodes.AliasCollision);

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].SourcePath).IsEqualTo("docs/a.md");
        _ = await Assert.That(entries[0].Message).Contains("/docs/b");
        _ = await Assert.That(fixture.Warnings.Any(w => w.Contains("/docs/b", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task AliasCollision_BetweenPages_OneWarningNamesAllFiles_OnEachFile()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/a.md", "---\naliases: /shared\n---\n");
        fixture.Write("docs/b.md", "---\naliases: /shared/\n---\n");

        var entries = Of(fixture, ContentDiagnosticCodes.AliasCollision);

        _ = await Assert
            .That(entries.Select(e => e.SourcePath).Order(StringComparer.Ordinal))
            .IsEquivalentTo(["docs/a.md", "docs/b.md"]);
        _ = await Assert
            .That(
                entries.All(e =>
                    e.Message.Contains("docs/a.md", StringComparison.Ordinal)
                    && e.Message.Contains("docs/b.md", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Aliases_Fixed_DisappearFromTheDiagnostics()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/a.md", "---\naliases: /shared\n---\n");
        fixture.Write("docs/b.md", "---\naliases: /shared\n---\n");
        _ = await Assert.That(Of(fixture, ContentDiagnosticCodes.AliasCollision)).IsNotEmpty();

        fixture.Write("docs/b.md", "---\naliases: /other\n---\n");
        _ = fixture.Store.Rebuild();
        _ = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>().Rebuild();

        _ = await Assert.That(Of(fixture, ContentDiagnosticCodes.AliasCollision)).IsEmpty();
    }

    [Test]
    public async Task ValidAliases_YieldNoDiagnostic()
    {
        using var fixture = new FlatFileFixture(OneCollection);
        fixture.Write("docs/a.md", "---\naliases:\n  - /old\n  - /older/\n---\n");

        _ = await Assert.That(Diagnostics(fixture).GetEntries()).IsEmpty();
    }
}
