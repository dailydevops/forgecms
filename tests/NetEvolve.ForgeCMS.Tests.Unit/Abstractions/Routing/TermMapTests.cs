namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public class TermMapTests
{
    private static TermSource Item(
        string path,
        object? tags = null,
        object? categories = null,
        DateTimeOffset? date = null
    ) =>
        new(
            new ContentPath(path),
            path,
            date,
            new Dictionary<string, object?> { ["tags"] = tags, ["categories"] = categories }
        );

    [Test]
    [Arguments("Web API", "web-api")]
    [Arguments("  Web   API  ", "web-api")]
    [Arguments("dotnet", "dotnet")]
    [Arguments("DotNet", "dotnet")]
    [Arguments("C#", "c")]
    [Arguments("C++ / C", "c-c")]
    [Arguments("Ärger", "ärger")]
    [Arguments("ＦＵＬＬ　ｗｉｄｔｈ", "full-width")]
    [Arguments("ﬁnal", "final")]
    [Arguments("²", "2")]
    [Arguments("日本語 タグ", "日本語-タグ")]
    [Arguments("a_b", "a-b")]
    [Arguments("../../etc/passwd", "etc-passwd")]
    [Arguments("<script>alert(1)</script>", "script-alert-1-script")]
    [Arguments("a\u0000b\nc\u202Ed", "a-b-c-d")]
    [Arguments("%2e%2e%2f", "2e-2e-2f")]
    [Arguments("𐐀𐐁", "𐐨𐐩")]
    public async Task Slug_FollowsTheRule(string term, string expected) =>
        _ = await Assert.That(TermMap.Slug(term)).IsEqualTo(expected);

    [Test]
    [Arguments("हिन्दी", "हिन्दी")]
    [Arguments("हिन्दी भाषा", "हिन्दी-भाषा")]
    [Arguments("ที่พัก", "ที่พัก")]
    [Arguments("ที่พัก ไทย", "ที่พัก-ไทย")]
    [Arguments("a\u0301", "a\u0301")]
    // A mark without a letter or digit before it is a separator; the mark of a letter after it is kept.
    [Arguments("a \u0301b", "a-b")]
    // Format characters (bidi controls, zero-width, soft hyphen) are removed as separators.
    [Arguments("a\u202Eb\u200Fc\u200Bd\u00ADe", "a-b-c-d-e")]
    [Arguments("हि\u202Eन्दी", "हि-न्दी")]
    public async Task Slug_KeepsCombiningMarksOfLetters(string term, string expected) =>
        _ = await Assert.That(TermMap.Slug(term)).IsEqualTo(expected);

    [Test]
    [Arguments("\u093F")]
    [Arguments("\u0E48\u0E34")]
    [Arguments("\u0301\u0301")]
    [Arguments("\u202E\u200F")]
    public async Task Slug_OnlyMarksOrFormatCharacters_IsNull(string term) =>
        _ = await Assert.That(TermMap.Slug(term)).IsNull();

    [Test]
    public async Task Build_TermOfOnlyCombiningMarks_IsIgnoredWithWarning()
    {
        var map = TermMap.Build([Item("a.md", tags: new List<object?> { "\u093F\u0301", "हिन्दी" })]);

        _ = await Assert.That(map.Terms(TermKind.Tag).Select(t => t.Slug)).IsEquivalentTo(["हिन्दी"]);
        _ = await Assert
            .That(map.Warnings.Select(w => (w.Code, w.File)))
            .IsEquivalentTo([(ContentDiagnosticCodes.InvalidTerm, "a.md")]);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("!!!")]
    [Arguments("---")]
    [Arguments("\u0301")]
    [Arguments("\uD800")]
    [Arguments("a\uDC00")]
    public async Task Slug_WithoutLetterOrDigitOrInvalidText_IsNull(string? term) =>
        _ = await Assert.That(TermMap.Slug(term)).IsNull();

    [Test]
    public async Task Slug_Bound_Is64Characters()
    {
        _ = await Assert.That(TermMap.Slug(new string('a', 64))).IsEqualTo(new string('a', 64));
        _ = await Assert.That(TermMap.Slug(new string('a', 65))).IsNull();
        // A hostile megabyte is refused before it is normalized.
        _ = await Assert.That(TermMap.Slug(new string('a', 1_000_000))).IsNull();
    }

    [Test]
    public async Task Slug_Expansion_IsBoundedToo() =>
        // U+FDFA expands to 18 characters under NFKC; four of them exceed the bound of the address form.
        _ = await Assert.That(TermMap.Slug(new string('\uFDFA', 4))).IsNull();

    [Test]
    public async Task Slug_IsStableUnderRepeatedApplication()
    {
        var once = TermMap.Slug("  Ünï Cödé / ＷＥＢ  ")!;

        _ = await Assert.That(TermMap.Slug(once)).IsEqualTo(once);
    }

    [Test]
    public async Task Build_InvalidShapesAndEntries_AreWarnedWithTheFile()
    {
        var map = TermMap.Build([
            Item("a.md", tags: new List<object?> { "ok", "!!!", 3, null }),
            Item("b.md", tags: new Dictionary<string, object?>()),
            Item("c.md", categories: 5),
        ]);

        var warnings = map.Warnings.Select(w => (w.Code, w.File)).ToList();

        _ = await Assert
            .That(warnings)
            .IsEquivalentTo([
                (ContentDiagnosticCodes.InvalidTerm, "a.md"),
                (ContentDiagnosticCodes.InvalidTerm, "a.md"),
                (ContentDiagnosticCodes.InvalidTerm, "a.md"),
                (ContentDiagnosticCodes.InvalidTerm, "b.md"),
                (ContentDiagnosticCodes.InvalidTerm, "c.md"),
            ]);
        _ = await Assert.That(map.Terms(TermKind.Tag).Select(t => t.Slug)).IsEquivalentTo(["ok"]);
    }

    [Test]
    public async Task Build_MoreThan50Entries_WarnsOncePerItem()
    {
        var map = TermMap.Build([Item("a.md", tags: Enumerable.Range(1, 80).Select(n => (object?)$"t{n}").ToList())]);

        _ = await Assert.That(map.Terms(TermKind.Tag).Count).IsEqualTo(50);
        _ = await Assert
            .That(map.Warnings.Where(w => w.Code == ContentDiagnosticCodes.TermLimitExceeded).Select(w => w.File))
            .IsEquivalentTo(["a.md"]);
    }

    [Test]
    public async Task Build_MoreThan5000TermsOnTheSite_WarnsOncePerFile()
    {
        var items = Enumerable
            .Range(0, 101)
            .Select(f =>
                Item($"f{f:000}.md", tags: Enumerable.Range(0, 50).Select(n => (object?)$"t{f * 50 + n}").ToList())
            );

        var map = TermMap.Build(items);

        _ = await Assert.That(map.Terms(TermKind.Tag).Count).IsEqualTo(5000);
        _ = await Assert
            .That(map.Warnings.Where(w => w.Code == ContentDiagnosticCodes.TermLimitExceeded).Select(w => w.File))
            .IsEquivalentTo(["f100.md"]);
    }

    [Test]
    public async Task Build_SpellingsDifferingOnlyInCase_AreMergedWithoutWarning()
    {
        var map = TermMap.Build([Item("b.md", tags: "dotnet"), Item("a.md", tags: "DotNet")]);

        _ = await Assert.That(map.Warnings).IsEmpty();
        _ = await Assert.That(map.Terms(TermKind.Tag).Single().Name).IsEqualTo("DotNet");
    }

    [Test]
    public async Task Build_SpellingsDifferingBeyondCase_WarnNamingBothFilesAndSpellings()
    {
        var map = TermMap.Build([Item("b.md", tags: "C"), Item("a.md", tags: "C#")]);

        var warnings = map.Warnings.Where(w => w.Code == ContentDiagnosticCodes.TermSpellingCollision).ToList();

        _ = await Assert.That(warnings.Select(w => w.File)).IsEquivalentTo(["a.md", "b.md"]);
        _ = await Assert
            .That(warnings[0].Message)
            .Contains("'C#'")
            .And.Contains("'C'")
            .And.Contains("a.md")
            .And.Contains("b.md");
        _ = await Assert.That(map.Terms(TermKind.Tag).Single().Name).IsEqualTo("C#");
    }

    [Test]
    public async Task Build_ControlCharactersInANameAreReplaced()
    {
        var map = TermMap.Build([Item("a.md", tags: "line\nbreak\u202E")]);

        _ = await Assert.That(map.Terms(TermKind.Tag).Single().Name).IsEqualTo("line?break?");
    }

    [Test]
    public async Task Listing_Arguments_AreChecked()
    {
        var map = TermMap.Build([Item("a.md", tags: "t")]);

        _ = await Assert.That(() => map.Listing(TermKind.Tag, null!, 1, 10)).Throws<ArgumentNullException>();
        _ = await Assert.That(() => map.Listing(TermKind.Tag, "t", 0, 10)).Throws<ArgumentOutOfRangeException>();
        _ = await Assert.That(() => map.Listing(TermKind.Tag, "t", 1, 101)).Throws<ArgumentOutOfRangeException>();
        _ = await Assert.That(() => TermMap.Build(null!)).Throws<ArgumentNullException>();
        _ = await Assert.That(() => map.Remove(TermKind.Tag, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Remove_DropsTheTerm()
    {
        var map = TermMap.Build([Item("a.md", tags: new List<object?> { "x", "y" })]);

        map.Remove(TermKind.Tag, ["x"]);

        _ = await Assert.That(map.Listing(TermKind.Tag, "x", 1, 10)).IsNull();
        _ = await Assert.That(map.Terms(TermKind.Tag).Select(t => t.Slug)).IsEquivalentTo(["y"]);
    }

    [Test]
    public async Task Empty_HasNoTerms()
    {
        _ = await Assert.That(TermMap.Empty.Terms(TermKind.Tag)).IsEmpty();
        _ = await Assert.That(TermMap.Empty.Warnings).IsEmpty();
    }

    [Test]
    public async Task TermAddresses_BuildTheFixedForms()
    {
        _ = await Assert.That(TermAddresses.Overview(TermKind.Tag)).IsEqualTo("/tags/");
        _ = await Assert.That(TermAddresses.Overview(TermKind.Category)).IsEqualTo("/categories/");
        _ = await Assert.That(TermAddresses.Term(TermKind.Tag, "x")).IsEqualTo("/tags/x/");
        _ = await Assert.That(TermAddresses.Page(TermKind.Category, "x", 2)).IsEqualTo("/categories/x/page/2/");
        _ = await Assert.That(() => TermAddresses.Term(TermKind.Tag, null!)).Throws<ArgumentNullException>();
    }
}
