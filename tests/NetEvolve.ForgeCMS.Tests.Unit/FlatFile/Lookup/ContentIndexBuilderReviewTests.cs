namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Lookup;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Lookup;

/// <summary>The warning for <c>status: review</c> together with <c>draft: false</c>.</summary>
public class ContentIndexBuilderReviewTests
{
    private static readonly CollectionDefinition Pages = new(
        "pages",
        "pages",
        new UrlPattern("/{path}"),
        null,
        "PageLayout"
    );

    private static LookupFile F(string path, params (string Key, object? Value)[] values) =>
        new(path, values.ToDictionary(v => v.Key, v => v.Value));

    [Test]
    [Arguments("review")]
    [Arguments("Review")]
    public async Task ReviewWithDraftFalse_WarnsWithTheFileOnly_AndThePageIsPublished(string status)
    {
        var result = ContentIndexBuilder.Build(Pages, [F("a.md", ("status", status), ("draft", false))]);

        var warning = result.Warnings.Single();
        _ = await Assert.That(warning.Code).IsEqualTo(LookupWarning.ReviewStatusContradiction);
        _ = await Assert.That(warning.Path).IsEqualTo("a.md");
        _ = await Assert.That(warning.Arguments.Values.Count).IsEqualTo(1);
        _ = await Assert.That(warning.Arguments.Values["file"]).IsEqualTo("a.md");
        _ = await Assert.That(result.Entries.Single(e => e.Kind == LookupEntryKind.Page).IsDraft).IsFalse();
    }

    [Test]
    public async Task ReviewWithoutADraftKey_IsPublishedToo_AndWarns()
    {
        var result = ContentIndexBuilder.Build(Pages, [F("a.md", ("status", "review"))]);

        _ = await Assert.That(result.Warnings.Single().Code).IsEqualTo(LookupWarning.ReviewStatusContradiction);
        _ = await Assert.That(result.Entries.Single(e => e.Kind == LookupEntryKind.Page).IsDraft).IsFalse();
    }

    [Test]
    public async Task ReviewWithDraftTrue_IsHidden_WithoutAWarning()
    {
        var result = ContentIndexBuilder.Build(Pages, [F("a.md", ("status", "review"), ("draft", true))]);

        _ = await Assert.That(result.Warnings).IsEmpty();
        _ = await Assert.That(result.Entries.Single(e => e.Kind == LookupEntryKind.Page).IsDraft).IsTrue();
    }

    [Test]
    public async Task OtherStatusValues_AreOrdinaryMetadata()
    {
        var result = ContentIndexBuilder.Build(
            Pages,
            [F("a.md", ("status", "idea")), F("b.md", ("status", 5)), F("c.md", ("status", null))]
        );

        _ = await Assert.That(result.Warnings).IsEmpty();
    }
}
