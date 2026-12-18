namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Lookup;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.FlatFile.Lookup;

public class ContentIndexBuilderAliasTests
{
    private static readonly CollectionDefinition Pages = new(
        "pages",
        "pages",
        new UrlPattern("/{path}"),
        null,
        "PageLayout"
    );

    private static ContentIndexResult Build(object? aliases, ReservedPrefixSet? reserved = null) =>
        ContentIndexBuilder.Build(
            Pages,
            [new LookupFile("a.md", new Dictionary<string, object?> { ["aliases"] = aliases })],
            reserved
        );

    private static IReadOnlyList<string> AliasesOf(ContentIndexResult r) =>
        r.Entries.Single(e => e.Kind == LookupEntryKind.Page).Aliases ?? [];

    [Test]
    public async Task Aliases_ListOrSingleString_AreNormalizedAndDeduplicated()
    {
        var list = Build(new List<object?> { "/old/", "/old", "/other" });
        var single = Build("/solo/");

        _ = await Assert.That(AliasesOf(list)).IsEquivalentTo(["/old", "/other"]);
        _ = await Assert.That(AliasesOf(single)).IsEquivalentTo(["/solo"]);
        _ = await Assert.That(list.Warnings).IsEmpty();
    }

    [Test]
    public async Task Aliases_WithoutTheKey_AreEmpty()
    {
        var r = ContentIndexBuilder.Build(Pages, [new LookupFile("a.md", new Dictionary<string, object?>())]);

        _ = await Assert.That(AliasesOf(r)).IsEmpty();
        _ = await Assert.That(r.Warnings).IsEmpty();
    }

    [Test]
    [Arguments(42)]
    [Arguments(true)]
    [Arguments(null)]
    public async Task Aliases_OfTheWrongType_AreIgnoredWithOneWarning(object? value)
    {
        var r = Build(value);

        _ = await Assert.That(AliasesOf(r)).IsEmpty();
        _ = await Assert.That(r.Warnings.Single().Code).IsEqualTo(LookupWarning.InvalidAlias);
        _ = await Assert.That(r.Warnings.Single().Path).IsEqualTo("a.md");
    }

    [Test]
    public async Task Aliases_InvalidItems_AreIgnoredOneByOne_WithTheValueInTheMessage()
    {
        var r = Build(new List<object?> { "/ok", "old", 7, "/a b" });

        _ = await Assert.That(AliasesOf(r)).IsEquivalentTo(["/ok"]);
        _ = await Assert.That(r.Warnings.Count).IsEqualTo(3);
        _ = await Assert.That(r.Warnings.All(w => w.Code == LookupWarning.InvalidAlias && w.Path == "a.md")).IsTrue();
        _ = await Assert
            .That(r.Warnings[0].Message + r.Warnings[1].Message + r.Warnings[2].Message)
            .Contains("'old'")
            .And.Contains("'/a b'");
    }

    [Test]
    public async Task Aliases_ReservedPrefixes_UseTheSameRulesAsPermalinks()
    {
        var r = Build(new List<object?> { "/api/x", "/media/y", "/fine" }, new ReservedPrefixSet(["/api"]));

        _ = await Assert.That(AliasesOf(r)).IsEquivalentTo(["/fine"]);
        _ = await Assert.That(r.Warnings.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Aliases_MoreThan32_RestIsIgnoredWithOneWarning()
    {
        var r = Build(Enumerable.Range(1, 33).Select(n => (object?)$"/o-{n}").ToList());

        _ = await Assert.That(AliasesOf(r).Count).IsEqualTo(32);
        _ = await Assert.That(r.Warnings.Single().Code).IsEqualTo(LookupWarning.InvalidAlias);
    }
}
