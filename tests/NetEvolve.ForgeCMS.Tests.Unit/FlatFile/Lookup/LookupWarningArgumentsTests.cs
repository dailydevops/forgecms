namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Lookup;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Lookup;

/// <summary>The named values of the lookup warnings (WP-131b); the English messages stay as they are.</summary>
public class LookupWarningArgumentsTests
{
    private static readonly CollectionDefinition Pages = new(
        "pages",
        "pages",
        new UrlPattern("/{path}"),
        null,
        "PageLayout"
    );

    private static readonly CollectionDefinition Posts = new(
        "blog",
        "blog",
        new UrlPattern("/blog/{slug}"),
        null,
        "PostLayout"
    );

    private static LookupFile F(string path, params (string Key, object? Value)[] values) =>
        new(path, values.ToDictionary(v => v.Key, v => v.Value));

    private static IReadOnlyDictionary<string, string> Only(IReadOnlyList<LookupWarning> warnings, string code) =>
        warnings.Single(w => w.Code == code).Arguments.Values;

    [Test]
    public async Task IgnoredPage_CarriesKindPageFileWinnerAndRoute()
    {
        var result = ContentIndexBuilder.Build(Pages, [F("a/index.md"), F("a.md")]);

        var values = Only(result.Warnings, LookupWarning.IgnoredPage);

        _ = await Assert.That(values["kind"]).IsEqualTo("page");
        _ = await Assert.That(values["file"]).IsEqualTo("a.md");
        _ = await Assert.That(values["winner"]).IsEqualTo("a/index.md");
        _ = await Assert.That(values["route"]).IsEqualTo("/a");
    }

    [Test]
    public async Task IgnoredOverview_CarriesKindOverviewFileWinnerAndRoute()
    {
        var result = ContentIndexBuilder.Build(Pages, [F("a.md"), F("a/b.md"), F("a/_index.md")]);

        var values = Only(result.Warnings, LookupWarning.IgnoredOverview);

        _ = await Assert.That(values["kind"]).IsEqualTo("overview");
        _ = await Assert.That(values["file"]).IsEqualTo("a/_index.md");
        _ = await Assert.That(values["winner"]).IsEqualTo("a.md");
    }

    [Test]
    public async Task DuplicateRoute_CarriesKindFilesRouteAndAllFiles()
    {
        var result = ContentIndexBuilder.Build(Posts, [F("2026-01-01-x.md"), F("2026-02-02-x.md")]);

        var values = Only(result.Warnings, LookupWarning.DuplicateRoute);

        _ = await Assert.That(values["kind"]).IsEqualTo("files");
        _ = await Assert.That(values["route"]).IsEqualTo("/blog/x");
        _ = await Assert.That(values["files"]).IsEqualTo("2026-01-01-x.md, 2026-02-02-x.md");
    }

    [Test]
    public async Task InvalidPermalink_CarriesFileValueAndAReasonKey_WhileTheMessageStaysEnglish()
    {
        var result = ContentIndexBuilder.Build(Pages, [F("a.md", ("permalink", "no-slash"))]);

        var warning = result.Warnings.Single();

        _ = await Assert
            .That(warning.Message)
            .IsEqualTo("Permalink 'no-slash' of 'a.md' is ignored: it does not start with '/'.");
        _ = await Assert.That(warning.Arguments.Values["kind"]).IsEqualTo("ignored");
        _ = await Assert.That(warning.Arguments.Values["file"]).IsEqualTo("a.md");
        _ = await Assert.That(warning.Arguments.Values["value"]).IsEqualTo("'no-slash'");
        _ = await Assert.That(warning.Arguments.Values["reason"]).IsEqualTo("noLeadingSlash");
    }

    [Test]
    public async Task InvalidAlias_CarriesKindValueOrLimit()
    {
        var wrongType = ContentIndexBuilder.Build(Pages, [F("a.md", ("aliases", 5))]).Warnings.Single();
        var bad = ContentIndexBuilder
            .Build(Pages, [F("a.md", ("aliases", new List<object?> { "/ok", "x" }))])
            .Warnings.Single();
        var many = ContentIndexBuilder
            .Build(Pages, [F("a.md", ("aliases", Enumerable.Range(0, 40).Select(i => (object?)$"/a{i}").ToList()))])
            .Warnings.Single();

        _ = await Assert.That(wrongType.Arguments.Values["kind"]).IsEqualTo("value");
        _ = await Assert.That(wrongType.Arguments.Values["reason"]).IsEqualTo("notStringOrList");
        _ = await Assert.That(bad.Arguments.Values["reason"]).IsEqualTo("noLeadingSlash");
        _ = await Assert.That(bad.Arguments.Values["value"]).IsEqualTo("'x'");
        _ = await Assert.That(many.Arguments.Values["kind"]).IsEqualTo("limit");
        _ = await Assert.That(many.Arguments.Values["limit"]).IsEqualTo("32");
        _ = await Assert.That(many.Arguments.Values["file"]).IsEqualTo("a.md");
    }

    [Test]
    public async Task TheArguments_AreNotPartOfTheIdentityOfAWarning()
    {
        var plain = new LookupWarning("X", "m", "p");
        var rich = plain with
        {
            Arguments = NetEvolve.ForgeCMS.Abstractions.Diagnostics.ContentDiagnosticArguments.Of(("a", "1")),
        };

        _ = await Assert.That(rich).IsEqualTo(plain);
        _ = await Assert.That(rich.GetHashCode()).IsEqualTo(plain.GetHashCode());
        _ = await Assert.That(rich.ToString()).IsEqualTo(plain.ToString());
        _ = await Assert.That(plain.ToString()).IsEqualTo("LookupWarning { Code = X, Message = m, Path = p }");
    }

    [Test]
    public async Task AWarning_WithoutArguments_HasEmptyOnes()
    {
        var warning = new LookupWarning("X", "m", "p");

        _ = await Assert.That(warning.Arguments.Values).IsEmpty();
        _ = await Assert.That((warning with { Arguments = null! }).Arguments.Values).IsEmpty();
    }
}
