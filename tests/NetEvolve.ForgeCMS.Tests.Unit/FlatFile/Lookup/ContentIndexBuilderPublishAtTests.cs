namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Lookup;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Lookup;

public class ContentIndexBuilderPublishAtTests
{
    private static readonly CollectionDefinition Pages = new(
        "pages",
        "pages",
        new UrlPattern("/{path}"),
        null,
        "PageLayout"
    );

    private static readonly DateTimeOffset Due = new(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);

    private static LookupFile F(string path, params (string Key, object? Value)[] values) =>
        new(path, values.ToDictionary(v => v.Key, v => v.Value));

    [Test]
    public async Task InvalidPublishAt_WarnsWithFileAndValue_AndHidesThePage()
    {
        var result = ContentIndexBuilder.Build(Pages, [F("a.md", ("publishAt", "tomorrow"))], null, Due);

        var warning = result.Warnings.Single();
        var entry = result.Entries.Single(e => e.Kind == LookupEntryKind.Page);

        _ = await Assert.That(warning.Code).IsEqualTo(LookupWarning.InvalidPublishAt);
        _ = await Assert.That(warning.Path).IsEqualTo("a.md");
        _ = await Assert.That(warning.Arguments.Values["kind"]).IsEqualTo("stored");
        _ = await Assert.That(warning.Arguments.Values["file"]).IsEqualTo("a.md");
        _ = await Assert.That(warning.Arguments.Values["value"]).IsEqualTo("'tomorrow'");
        _ = await Assert.That(entry.IsDraft).IsTrue();
        _ = await Assert.That(entry.PublishAt).IsNull();
    }

    [Test]
    public async Task ValidPublishAt_HasNoWarning_AndIsHiddenUntilTheInstant()
    {
        var files = new[] { F("a.md", ("publishAt", "2027-03-01T09:00:00Z")) };

        var unevaluated = ContentIndexBuilder.Build(Pages, files);
        var before = ContentIndexBuilder.Build(Pages, files, null, Due.AddTicks(-1));
        var at = ContentIndexBuilder.Build(Pages, files, null, Due);

        _ = await Assert.That(at.Warnings).IsEmpty();
        _ = await Assert.That(unevaluated.Entries.Single(e => e.Kind == LookupEntryKind.Page).IsDraft).IsTrue();
        _ = await Assert.That(before.Entries.Single(e => e.Kind == LookupEntryKind.Page).IsDraft).IsTrue();
        var entry = at.Entries.Single(e => e.Kind == LookupEntryKind.Page);
        _ = await Assert.That(entry.IsDraft).IsFalse();
        _ = await Assert.That(entry.PublishAt).IsEqualTo(Due);
    }

    [Test]
    public async Task PublishAtWithDraftTrue_IsIgnored_AndAPageWithoutOneIsUnaffected()
    {
        var result = ContentIndexBuilder.Build(
            Pages,
            [F("a.md", ("draft", true), ("publishAt", "2020-01-01")), F("b.md")],
            null,
            Due
        );

        var a = result.Entries.Single(e => e.Path.Value == "pages/a.md");
        var b = result.Entries.Single(e => e.Path.Value == "pages/b.md");

        _ = await Assert.That(a.IsDraft).IsTrue();
        _ = await Assert.That(a.PublishAt).IsNull();
        _ = await Assert.That(b.IsDraft).IsFalse();
    }

    [Test]
    public async Task CascadedPublishAt_IsNotApplied()
    {
        var cascade = new Dictionary<string, object?> { ["publishAt"] = "2099-01-01" };
        var result = ContentIndexBuilder.Build(Pages, [F("d/_index.md", ("cascade", cascade)), F("d/a.md")], null, Due);

        var entry = result.Entries.Single(e => e.Path.Value == "pages/d/a.md");

        _ = await Assert.That(entry.IsDraft).IsFalse();
        _ = await Assert.That(entry.PublishAt).IsNull();
    }
}
