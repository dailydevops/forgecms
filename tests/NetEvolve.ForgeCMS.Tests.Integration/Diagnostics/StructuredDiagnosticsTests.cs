namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

/// <summary>
/// The producers fill the named values of every entry as the table of <c>docs/diagnostics.md</c> says (WP-131b): the
/// stored-content scan, the route index, the asset store and the draft check.
/// </summary>
public class StructuredDiagnosticsTests
{
    private const string Config = """
        site:
          title: T
          baseUrl: https://example.org
        collections:
          - name: docs
            folder: docs
            urlPattern: /docs/{path}
            defaultSlot: PageLayout
          - name: gone
            folder: gone
            urlPattern: /gone/{path}
            defaultSlot: PageLayout
        """;

    private const string TermConfig = """
        site:
          title: T
          baseUrl: https://example.org
        collections:
          - name: docs
            folder: docs
            urlPattern: /{path}
            defaultSlot: PageLayout
        """;

    private static string Page(string extra = "") => $"---\ntitle: T\n{extra}---\nbody\n";

    private static IReadOnlyList<ContentDiagnosticEntry> All(FlatFileFixture fixture)
    {
        var index = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>();
        _ = fixture.Services.GetRequiredService<IAssetStore>();
        _ = fixture.Store.Rebuild();
        _ = index.Rebuild();
        return fixture.Services.GetRequiredService<IContentDiagnostics>().GetEntries();
    }

    // The value names of an entry must be those of the one documented row of its code and kind, all present.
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

    [Test]
    public async Task EveryStoredContentEntry_CarriesTheDocumentedArguments()
    {
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("docs/bad.md", "---\ntitle: [unclosed\n---\nbody\n");
        fixture.Write("docs/a/index.md", Page());
        fixture.Write("docs/a.md", Page());
        fixture.Write("docs/owner.md", Page("owner: a b\n"));
        fixture.Write("docs/p.md", Page("permalink: nope\n"));
        fixture.Write("docs/q.md", Page("aliases:\n  - x\n"));
        fixture.Write("docs/s.md", Page("aliases:\n  - /docs/a\n"));
        fixture.Write("docs/r1.md", Page("aliases:\n  - /dup\n"));
        fixture.Write("docs/r2.md", Page("aliases:\n  - /dup\n"));
        fixture.Write("docs/t.md", Page("permalink: /same\n"));
        fixture.Write("docs/u.md", Page("permalink: /same\n"));
        fixture.Write("docs/m/index.md", Page("permalink: /moved\n"));
        fixture.Write("docs/m/my pic.png", "binary");

        var entries = All(fixture);

        var codes = entries.Select(e => e.Code).Distinct().Order().ToArray();
        string[] expected =
        [
            ContentDiagnosticCodes.AliasCollision,
            ContentDiagnosticCodes.AssetNotMoved,
            ContentDiagnosticCodes.IgnoredFile,
            ContentDiagnosticCodes.InvalidAlias,
            ContentDiagnosticCodes.InvalidFrontMatter,
            ContentDiagnosticCodes.InvalidOwner,
            ContentDiagnosticCodes.InvalidPermalink,
            ContentDiagnosticCodes.MissingFolder,
            ContentDiagnosticCodes.PermalinkCollision,
        ];
        _ = await Assert.That(expected.Except(codes)).IsEmpty();
        _ = await Assert.That(entries.Select(Violation).Where(v => v is not null)).IsEmpty();
    }

    [Test]
    public async Task EveryTermEntry_CarriesTheDocumentedArguments()
    {
        using var fixture = new FlatFileFixture(TermConfig);
        var many = string.Join(", ", Enumerable.Range(1, 60).Select(n => $"'t{n}'"));
        fixture.Write("docs/a.md", $"---\ntags: ['C#', 'DotNet', '!!!', 5, {many}]\ncategories: {{a: b}}\n---\nx\n");
        fixture.Write("docs/b.md", "---\ntags: ['C', 'dotnet']\n---\nx\n");
        fixture.Write("docs/tags/web.md", "---\ntitle: Real\n---\nx\n");
        fixture.Write("docs/c.md", "---\ntags: [web]\n---\nx\n");

        var entries = All(fixture);

        string[] expected =
        [
            ContentDiagnosticCodes.InvalidTerm,
            ContentDiagnosticCodes.TermAddressCollision,
            ContentDiagnosticCodes.TermLimitExceeded,
            ContentDiagnosticCodes.TermSpellingCollision,
        ];
        _ = await Assert.That(expected.Except(entries.Select(e => e.Code))).IsEmpty();
        _ = await Assert.That(entries.Select(Violation).Where(v => v is not null)).IsEmpty();
        var spelling = entries.First(e => e.Code == ContentDiagnosticCodes.TermSpellingCollision).Arguments.Values;
        _ = await Assert.That(spelling["first"]).IsEqualTo("C#");
        _ = await Assert.That(spelling["second"]).IsEqualTo("C");
        _ = await Assert.That(spelling["key"]).IsEqualTo("tags");
    }

    [Test]
    public async Task ValuesFromContent_AreBoundedAtCreation()
    {
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("docs/a.md", Page("permalink: '" + new string('x', 400) + "'\n"));

        var entry = All(fixture).Single(e => e.Code == ContentDiagnosticCodes.InvalidPermalink);

        _ = await Assert.That(entry.Arguments.Values["value"].Length).IsLessThanOrEqualTo(200);
        _ = await Assert.That(entry.Arguments.Values["reason"]).IsEqualTo("noLeadingSlash");
    }

    [Test]
    public async Task TheMessagesStayEnglish_AndUnchanged()
    {
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("docs/p.md", Page("permalink: nope\n"));

        var entry = All(fixture).Single(e => e.Code == ContentDiagnosticCodes.InvalidPermalink);

        _ = await Assert
            .That(entry.Message)
            .IsEqualTo("Permalink 'nope' of 'p.md' is ignored: it does not start with '/'.");
    }

    [Test]
    public async Task TheDraftCheck_ForwardsTheArgumentsOfTheIndex(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("docs/other.md", Page());
        fixture.Write("docs/n/index.md", Page());
        fixture.Write("docs/n/my pic.png", "binary");
        fixture.Write("docs/b.md", Page("permalink: /taken\n"));
        _ = All(fixture);
        var check = fixture.Services.GetRequiredService<IContentDraftCheck>();

        var invalid = await check.CheckAsync(new ContentPath("docs/x.md"), "text", "no-slash", ct);
        var collides = await check.CheckAsync(new ContentPath("docs/x.md"), "text", "/taken", ct);
        var unmoved = await check.CheckAsync(new ContentPath("docs/n/index.md"), "text", "/moved", ct);
        var tooLong = await check.CheckAsync(new ContentPath("docs/x.md"), "text", "/" + new string('a', 2100), ct);

        _ = await Assert.That(invalid.Single().Arguments.Values["reason"]).IsEqualTo("noLeadingSlash");
        _ = await Assert.That(invalid.Single().Arguments.Values["kind"]).IsEqualTo("draft");
        _ = await Assert.That(collides.Single().Code).IsEqualTo(ContentDiagnosticCodes.PermalinkCollision);
        _ = await Assert.That(collides.Single().Arguments.Values["address"]).IsEqualTo("/taken");
        var file = unmoved.Single(e => e.Code == ContentDiagnosticCodes.AssetNotMoved);
        _ = await Assert.That(file.Arguments.Values["file"]).IsEqualTo("my pic.png");
        _ = await Assert.That(file.Arguments.Values["permalink"]).IsEqualTo("/moved");
        _ = await Assert.That(file.Arguments.Values["reason"]).IsEqualTo("forbiddenCharacter");
        _ = await Assert.That(tooLong.Single().Arguments.Values["reason"]).IsEqualTo("tooLong");
        _ = await Assert.That(Violation(invalid.Single())).IsNull();
        _ = await Assert.That(Violation(file)).IsNull();
        _ = await Assert.That(Violation(tooLong.Single())).IsNull();
    }
}
